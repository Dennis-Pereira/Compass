namespace Compass.Domain.Entities;

public class ParticipantCapability
{
    public Guid Id { get; set; }
    public Guid ParticipantId { get; set; }
    public string DocumentType { get; set; } = null!;
    public string ProcessId { get; set; } = null!;
    public string TransportProfile { get; set; } = null!;
    public string EndpointUrl { get; set; } = null!;
    public Guid? CertificateId { get; set; }
    public bool IsActive { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }

    public Participant Participant { get; set; } = null!;
    public Certificate? Certificate { get; set; }
}
