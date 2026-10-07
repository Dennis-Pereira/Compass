namespace Compass.Application.ClientApplications.Models;

public sealed record CreatedClientApplicationDto(Guid Id, string Name, string Code, bool IsActive, DateTimeOffset CreatedAt);
