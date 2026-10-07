using Compass.Domain.Entities;
using Compass.Domain.Enums;

namespace Compass.Application.Invoices.Models;

/// <summary>Invoice status read model. The stored request payload is deliberately not included.</summary>
public sealed record InvoiceDto(
    Guid Id,
    Guid ClientApplicationId,
    string ExternalInvoiceId,
    string InvoiceNumber,
    Guid SenderParticipantId,
    string ReceiverIdentifierScheme,
    string ReceiverIdentifierValue,
    InvoiceDirection Direction,
    InvoiceStatus Status,
    string Currency,
    decimal TotalAmount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt)
{
    public static InvoiceDto From(Invoice entity) => new(
        entity.Id,
        entity.ClientApplicationId,
        entity.ExternalInvoiceId,
        entity.InvoiceNumber,
        entity.SenderParticipantId,
        entity.ReceiverIdentifierScheme,
        entity.ReceiverIdentifierValue,
        entity.Direction,
        entity.Status,
        entity.Currency,
        entity.TotalAmount,
        entity.CreatedAt,
        entity.UpdatedAt);
}
