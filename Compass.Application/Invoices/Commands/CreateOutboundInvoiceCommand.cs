using System.Text.Json;
using Compass.Application.Invoices.Models;
using MediatR;

namespace Compass.Application.Invoices.Commands;

public sealed record CreateOutboundInvoiceCommand(
    Guid ClientApplicationId,
    string? ExternalInvoiceId,
    Guid SenderParticipantId,
    string? ReceiverIdentifierScheme,
    string? ReceiverIdentifierValue,
    string? InvoiceNumber,
    string? Currency,
    decimal TotalAmount,
    JsonElement InvoiceData,
    Guid CorrelationId) : IRequest<AcceptedInvoiceDto>
{
    public string? ExternalInvoiceId { get; } = ExternalInvoiceId?.Trim();
    public string? ReceiverIdentifierScheme { get; } = ReceiverIdentifierScheme?.Trim();
    public string? ReceiverIdentifierValue { get; } = ReceiverIdentifierValue?.Trim();
    public string? InvoiceNumber { get; } = InvoiceNumber?.Trim();
    public string? Currency { get; } = Currency?.Trim().ToUpperInvariant();
}
