using Compass.Application.Abstractions.Persistence;
using Compass.Application.Exceptions;
using Compass.Domain.Entities;
using MediatR;

namespace Compass.Application.ClientApplications;

public sealed record GetClientApplicationQuery(Guid Id) : IRequest<ClientApplicationResult>;

public sealed record ClientApplicationResult(
    Guid Id,
    string Name,
    string Code,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt)
{
    public static ClientApplicationResult From(ClientApplication entity) =>
        new(entity.Id, entity.Name, entity.Code, entity.IsActive, entity.CreatedAt, entity.UpdatedAt);
}

public sealed class GetClientApplicationHandler(IClientApplicationRepository clientApplications)
    : IRequestHandler<GetClientApplicationQuery, ClientApplicationResult>
{
    public async Task<ClientApplicationResult> Handle(GetClientApplicationQuery query, CancellationToken cancellationToken)
    {
        var clientApplication = await clientApplications.GetByIdAsync(query.Id, cancellationToken)
            ?? throw new NotFoundException("Client application was not found.");

        return ClientApplicationResult.From(clientApplication);
    }
}
