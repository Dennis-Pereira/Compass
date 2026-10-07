using Compass.Domain.Entities;
using Compass.Domain.Enums;

namespace Compass.Application.Participants.Models;

public sealed record ParticipantDto(
    Guid Id,
    Guid ClientApplicationId,
    string Name,
    CompassEnvironment Environment,
    bool IsActive,
    IReadOnlyList<ParticipantIdentifierDto> Identifiers,
    IReadOnlyList<ParticipantCapabilityDto> Capabilities,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt)
{
    public static ParticipantDto From(Participant entity) => new(
        entity.Id,
        entity.ClientApplicationId,
        entity.Name,
        entity.Environment,
        entity.IsActive,
        entity.Identifiers.Select(ParticipantIdentifierDto.From).ToList(),
        entity.Capabilities.Select(ParticipantCapabilityDto.From).ToList(),
        entity.CreatedAt,
        entity.UpdatedAt);
}
