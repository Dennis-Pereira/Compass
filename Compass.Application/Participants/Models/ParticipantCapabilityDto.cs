using Compass.Domain.Entities;

namespace Compass.Application.Participants.Models;

public sealed record ParticipantCapabilityDto(
    Guid Id,
    string DocumentType,
    string ProcessId,
    string TransportProfile,
    string EndpointUrl,
    Guid? CertificateId,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt)
{
    public static ParticipantCapabilityDto From(ParticipantCapability entity) => new(
        entity.Id,
        entity.DocumentType,
        entity.ProcessId,
        entity.TransportProfile,
        entity.EndpointUrl,
        entity.CertificateId,
        entity.IsActive,
        entity.CreatedAt,
        entity.UpdatedAt);
}
