using Compass.Application.Participants.Models;
using Compass.Domain.Enums;
using MediatR;

namespace Compass.Application.Participants.Commands;

public sealed record CreateParticipantCommand(
    Guid ClientApplicationId,
    string? Name,
    CompassEnvironment? Environment,
    IReadOnlyList<CreateParticipantIdentifierDto>? Identifiers) : IRequest<CreatedParticipantDto>
{
    public string? Name { get; } = Name?.Trim();
}
