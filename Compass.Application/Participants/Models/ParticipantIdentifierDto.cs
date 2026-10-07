using Compass.Domain.Entities;

namespace Compass.Application.Participants.Models;

public sealed record ParticipantIdentifierDto(Guid Id, string Scheme, string Value, bool IsPrimary, DateTimeOffset CreatedAt)
{
    public static ParticipantIdentifierDto From(ParticipantIdentifier entity) =>
        new(entity.Id, entity.Scheme, entity.Value, entity.IsPrimary, entity.CreatedAt);
}
