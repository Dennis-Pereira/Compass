namespace Compass.Domain.Entities;

public class ParticipantIdentifier
{
    public Guid Id { get; set; }
    public Guid ParticipantId { get; set; }
    public string Scheme { get; set; } = null!;
    public string Value { get; set; } = null!;
    public bool IsPrimary { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public Participant Participant { get; set; } = null!;
}
