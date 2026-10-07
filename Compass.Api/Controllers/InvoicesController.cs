using Compass.Api.Contracts;
using Compass.Api.Contracts.Invoices;
using Compass.Application.Invoices.Commands;
using Compass.Application.Invoices.Models;
using Compass.Application.Invoices.Queries;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Compass.Api.Controllers;

[ApiController]
[Route("api/invoices")]
public sealed class InvoicesController(ISender sender) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create(CreateOutboundInvoiceRequest request, CancellationToken cancellationToken)
    {
        // CorrelationIdMiddleware sets TraceIdentifier to a valid Guid; an empty Guid would fail validation.
        var correlationId = Guid.TryParse(HttpContext.TraceIdentifier, out var id) ? id : Guid.Empty;

        var command = new CreateOutboundInvoiceCommand(
            request.ClientApplicationId,
            request.ExternalInvoiceId,
            request.SenderParticipantId,
            request.ReceiverIdentifier?.Scheme,
            request.ReceiverIdentifier?.Value,
            request.InvoiceNumber,
            request.Currency,
            request.TotalAmount,
            request.InvoiceData ?? default,
            correlationId);

        var result = await sender.Send(command, cancellationToken);

        // 202: the invoice is durably queued; DBN processing has not happened yet.
        return AcceptedAtAction(nameof(Get), new { invoiceId = result.InvoiceId },
            ApiResponse<AcceptedInvoiceDto>.Ok(result, "Invoice accepted for processing."));
    }

    [HttpGet("{invoiceId}")]
    public async Task<IActionResult> Get(Guid invoiceId, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetInvoiceQuery(invoiceId), cancellationToken);

        return Ok(ApiResponse<InvoiceDto>.Ok(result, "Invoice retrieved successfully."));
    }
}
