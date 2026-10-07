using Compass.Domain.Enums;

namespace Compass.Application.Participants.Models;

public sealed record CreatedParticipantDto(
    Guid Id,
    Guid ClientApplicationId,
    string Name,
    CompassEnvironment Environment,
    bool IsActive,
    IReadOnlyList<CreatedParticipantIdentifierDto> Identifiers,
    DateTimeOffset CreatedAt);
