using Compass.Application.Abstractions.Persistence;
using Compass.Application.Exceptions;
using Compass.Application.Messages.Models;
using MediatR;

namespace Compass.Application.Messages.Queries;

public sealed class GetMessageQueryHandler(IMessageRepository messages) : IRequestHandler<GetMessageQuery, MessageDto>
{
    public async Task<MessageDto> Handle(GetMessageQuery query, CancellationToken cancellationToken)
    {
        var message = await messages.GetByIdAsync(query.MessageId, cancellationToken)
            ?? throw new NotFoundException("Message was not found.");

        return MessageDto.From(message);
    }
}
