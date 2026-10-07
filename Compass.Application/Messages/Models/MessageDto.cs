using Compass.Domain.Entities;
using Compass.Domain.Enums;

namespace Compass.Application.Messages.Models;

/// <summary>Operational message status. Participant identifier values and payloads are deliberately not included.</summary>
public sealed record MessageDto(
    Guid Id,
    Guid InvoiceId,
    Guid CorrelationId,
    string? DbnMessageId,
    MessageDirection Direction,
    CompassEnvironment Environment,
    MessageStatus Status,
    string? DocumentType,
    string? ProcessId,
    string? SmpUrl,
    string? As4Endpoint,
    int RetryCount,
    DateTimeOffset? NextRetryAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset? QueuedAt,
    DateTimeOffset? SentAt,
    DateTimeOffset? AcknowledgedAt,
    DateTimeOffset? CompletedAt,
    string? LastErrorCode,
    string? LastErrorMessage)
{
    public static MessageDto From(Message entity) => new(
        entity.Id,
        entity.InvoiceId,
        entity.CorrelationId,
        entity.DbnMessageId,
        entity.Direction,
        entity.Environment,
        entity.Status,
        entity.DocumentType,
        entity.ProcessId,
        entity.SmpUrl,
        entity.As4Endpoint,
        entity.RetryCount,
        entity.NextRetryAt,
        entity.CreatedAt,
        entity.QueuedAt,
        entity.SentAt,
        entity.AcknowledgedAt,
        entity.CompletedAt,
        entity.LastErrorCode,
        entity.LastErrorMessage);
}
