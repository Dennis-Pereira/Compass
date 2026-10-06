using Compass.Domain.Enums;

namespace Compass.Domain.Entities;

public class Message
{
    public Guid Id { get; set; }
    public Guid InvoiceId { get; set; }
    public Guid CorrelationId { get; set; }
    public string? DbnMessageId { get; set; }
    public MessageDirection Direction { get; set; }
    public CompassEnvironment Environment { get; set; }
    public string SenderParticipantIdentifier { get; set; } = null!;
    public string ReceiverParticipantIdentifier { get; set; } = null!;
    public string? DocumentType { get; set; }
    public string? ProcessId { get; set; }
    public MessageStatus Status { get; set; }
    public string? SmpUrl { get; set; }
    public string? As4Endpoint { get; set; }
    public int RetryCount { get; set; }
    public DateTimeOffset? NextRetryAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? QueuedAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    public DateTimeOffset? AcknowledgedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? LastErrorCode { get; set; }
    public string? LastErrorMessage { get; set; }

    public Invoice Invoice { get; set; } = null!;
    public List<MessageAttempt> Attempts { get; set; } = [];
}
