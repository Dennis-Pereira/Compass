namespace Compass.Application.Participants.Models;

public sealed record CreatedParticipantCapabilityDto(
    Guid Id,
    Guid ParticipantId,
    string DocumentType,
    string ProcessId,
    string TransportProfile,
    string EndpointUrl,
    Guid? CertificateId,
    bool IsActive,
    DateTimeOffset CreatedAt);
