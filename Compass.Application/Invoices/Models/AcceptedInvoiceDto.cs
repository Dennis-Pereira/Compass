using Compass.Domain.Enums;

namespace Compass.Application.Invoices.Models;

public sealed record AcceptedInvoiceDto(
    Guid InvoiceId,
    Guid MessageId,
    string ExternalInvoiceId,
    InvoiceStatus Status,
    Guid CorrelationId,
    DateTimeOffset AcceptedAt);
