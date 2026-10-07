using Compass.Application.Participants.Models;
using MediatR;

namespace Compass.Application.Participants.Queries;

public sealed record GetParticipantQuery(Guid Id) : IRequest<ParticipantDto>;
