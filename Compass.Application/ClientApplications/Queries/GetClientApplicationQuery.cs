using Compass.Application.ClientApplications.Models;
using MediatR;

namespace Compass.Application.ClientApplications.Queries;

public sealed record GetClientApplicationQuery(Guid Id) : IRequest<ClientApplicationDto>;
