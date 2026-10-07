namespace Compass.Application.Participants.Models;

public sealed record CreatedParticipantIdentifierDto(Guid Id, string Scheme, string Value, bool IsPrimary);
