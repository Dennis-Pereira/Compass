namespace Compass.Domain.Entities;

public class MessageAttempt
{
    public Guid Id { get; set; }
    public Guid MessageId { get; set; }
    public int AttemptNumber { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? EndpointUrl { get; set; }
    public bool Succeeded { get; set; }
    public int? HttpStatusCode { get; set; }
    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }
    public long? DurationMs { get; set; }

    public Message Message { get; set; } = null!;
}
