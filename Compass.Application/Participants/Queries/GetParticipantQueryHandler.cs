using Compass.Application.Abstractions.Persistence;
using Compass.Application.Exceptions;
using Compass.Application.Participants.Models;
using MediatR;

namespace Compass.Application.Participants.Queries;

public sealed class GetParticipantQueryHandler(IParticipantRepository participants)
    : IRequestHandler<GetParticipantQuery, ParticipantDto>
{
    public async Task<ParticipantDto> Handle(GetParticipantQuery query, CancellationToken cancellationToken)
    {
        var participant = await participants.GetByIdWithDetailsAsync(query.Id, cancellationToken)
            ?? throw new NotFoundException("Participant was not found.");

        return ParticipantDto.From(participant);
    }
}
