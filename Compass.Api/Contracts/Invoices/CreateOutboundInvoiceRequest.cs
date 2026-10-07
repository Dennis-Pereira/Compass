using System.Text.Json;

namespace Compass.Api.Contracts.Invoices;

// Properties are nullable so missing values reach FluentValidation instead of failing model binding.
public sealed record CreateOutboundInvoiceRequest(
    Guid ClientApplicationId,
    string? ExternalInvoiceId,
    Guid SenderParticipantId,
    ReceiverIdentifierRequest? ReceiverIdentifier,
    string? InvoiceNumber,
    string? Currency,
    decimal TotalAmount,
    JsonElement? InvoiceData);
