using Compass.Application.ClientApplications.Models;
using MediatR;

namespace Compass.Application.ClientApplications.Commands;

public sealed record CreateClientApplicationCommand(string? Name, string? Code) : IRequest<CreatedClientApplicationDto>
{
    public string? Name { get; } = Name?.Trim();
    public string? Code { get; } = Code?.Trim();
}
