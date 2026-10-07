using Compass.Domain.Entities;

namespace Compass.Application.ClientApplications.Models;

public sealed record ClientApplicationDto(
    Guid Id,
    string Name,
    string Code,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt)
{
    public static ClientApplicationDto From(ClientApplication entity) =>
        new(entity.Id, entity.Name, entity.Code, entity.IsActive, entity.CreatedAt, entity.UpdatedAt);
}
