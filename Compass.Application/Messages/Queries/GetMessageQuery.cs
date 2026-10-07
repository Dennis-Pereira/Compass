using Compass.Application.Messages.Models;
using MediatR;

namespace Compass.Application.Messages.Queries;

public sealed record GetMessageQuery(Guid MessageId) : IRequest<MessageDto>;
