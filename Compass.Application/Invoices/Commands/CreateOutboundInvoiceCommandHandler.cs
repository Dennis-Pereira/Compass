using Compass.Application.Abstractions.Persistence;
using Compass.Application.Exceptions;
using Compass.Application.Invoices.Models;
using Compass.Domain.Entities;
using Compass.Domain.Enums;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Compass.Application.Invoices.Commands;

/// <summary>
/// Durable intake only: validates, persists Invoice + Message + AuditEvent in one transaction and returns.
/// Discovery, document generation and delivery happen later, outside the HTTP request.
/// </summary>
public sealed class CreateOutboundInvoiceCommandHandler(
    IClientApplicationRepository clientApplications,
    IParticipantRepository participants,
    IInvoiceRepository invoices,
    IMessageRepository messages,
    IAuditEventRepository auditEvents,
    IUnitOfWork unitOfWork,
    ILogger<CreateOutboundInvoiceCommandHandler> logger)
    : IRequestHandler<CreateOutboundInvoiceCommand, AcceptedInvoiceDto>
{
    public async Task<AcceptedInvoiceDto> Handle(CreateOutboundInvoiceCommand command, CancellationToken cancellationToken)
    {
        var clientApplication = await clientApplications.GetByIdAsync(command.ClientApplicationId, cancellationToken)
            ?? throw new NotFoundException("Client application was not found.");

        if (!clientApplication.IsActive)
        {
            throw new ConflictException("Client application is inactive.");
        }

        var sender = await participants.GetByIdWithDetailsAsync(command.SenderParticipantId, cancellationToken)
            ?? throw new NotFoundException("Sender participant was not found.");

        if (!sender.IsActive)
        {
            throw new ConflictException("Sender participant is inactive.");
        }

        if (sender.ClientApplicationId != command.ClientApplicationId)
        {
            throw new ConflictException("Sender participant does not belong to the specified client application.");
        }

        var primaryIdentifiers = sender.Identifiers.Where(i => i.IsPrimary).ToList();
        if (primaryIdentifiers.Count != 1)
        {
            throw new ConflictException("Sender participant does not have exactly one primary identifier.");
        }

        // Checked up front for a clean 409; the unique ClientApplicationId + ExternalInvoiceId index remains the final guard.
        if (await invoices.ExistsByExternalInvoiceIdAsync(command.ClientApplicationId, command.ExternalInvoiceId!, cancellationToken))
        {
            throw new ConflictException("An invoice with the same external invoice ID already exists.");
        }

        var now = DateTimeOffset.UtcNow;

        var invoice = new Invoice
        {
            Id = Guid.NewGuid(),
            ClientApplicationId = command.ClientApplicationId,
            ExternalInvoiceId = command.ExternalInvoiceId!,
            InvoiceNumber = command.InvoiceNumber!,
            SenderParticipantId = command.SenderParticipantId,
            ReceiverIdentifierScheme = command.ReceiverIdentifierScheme!,
            ReceiverIdentifierValue = command.ReceiverIdentifierValue!,
            Direction = InvoiceDirection.Outbound,
            Status = InvoiceStatus.Queued,
            Currency = command.Currency!,
            TotalAmount = command.TotalAmount,
            RequestPayloadJson = command.InvoiceData.GetRawText(),
            CreatedAt = now
        };

        // Identifier columns hold the bare values; DBN wire formatting is defined later from the DBN specifications.
        var message = new Message
        {
            Id = Guid.NewGuid(),
            InvoiceId = invoice.Id,
            CorrelationId = command.CorrelationId,
            Direction = MessageDirection.Outbound,
            Environment = sender.Environment,
            SenderParticipantIdentifier = primaryIdentifiers[0].Value,
            ReceiverParticipantIdentifier = command.ReceiverIdentifierValue!,
            Status = MessageStatus.Queued,
            RetryCount = 0,
            CreatedAt = now,
            QueuedAt = now
        };

        var auditEvent = new AuditEvent
        {
            Id = Guid.NewGuid(),
            CorrelationId = command.CorrelationId,
            MessageId = message.Id,
            InvoiceId = invoice.Id,
            EventType = "OutboundInvoiceAccepted",
            Description = "Outbound invoice accepted for processing.",
            CreatedAt = now
        };

        invoices.Add(invoice);
        messages.Add(message);
        auditEvents.Add(auditEvent);

        // One SaveChanges: all three rows are committed together or not at all.
        await unitOfWork.SaveChangesAsync(cancellationToken);

        // Payload and identifier values are intentionally not logged.
        logger.LogInformation(
            "Outbound invoice {InvoiceId} accepted as message {MessageId} for client application {ClientApplicationId} (external invoice {ExternalInvoiceId}, correlation {CorrelationId})",
            invoice.Id, message.Id, invoice.ClientApplicationId, invoice.ExternalInvoiceId, command.CorrelationId);

        return new AcceptedInvoiceDto(invoice.Id, message.Id, invoice.ExternalInvoiceId, invoice.Status, command.CorrelationId, now);
    }
}
