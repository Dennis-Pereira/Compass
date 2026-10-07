using Compass.Application.Abstractions.Persistence;
using Compass.Application.ClientApplications.Models;
using Compass.Application.Exceptions;
using MediatR;

namespace Compass.Application.ClientApplications.Queries;

public sealed class GetClientApplicationQueryHandler(IClientApplicationRepository clientApplications)
    : IRequestHandler<GetClientApplicationQuery, ClientApplicationDto>
{
    public async Task<ClientApplicationDto> Handle(GetClientApplicationQuery query, CancellationToken cancellationToken)
    {
        var clientApplication = await clientApplications.GetByIdAsync(query.Id, cancellationToken)
            ?? throw new NotFoundException("Client application was not found.");

        return ClientApplicationDto.From(clientApplication);
    }
}
