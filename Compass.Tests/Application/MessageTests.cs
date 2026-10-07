using Compass.Application.Exceptions;
using Compass.Application.Messages.Models;
using Compass.Application.Messages.Queries;
using Compass.Domain.Entities;
using Compass.Domain.Enums;

namespace Compass.Tests.Application;

public class MessageTests
{
    private readonly FakeMessageRepository _messages = new();

    [Fact]
    public async Task GetMessage_Existing_ReturnsDto()
    {
        var message = new Message
        {
            Id = Guid.NewGuid(),
            InvoiceId = Guid.NewGuid(),
            CorrelationId = Guid.NewGuid(),
            Direction = MessageDirection.Outbound,
            Environment = CompassEnvironment.Test,
            SenderParticipantIdentifier = "SENDER",
            ReceiverParticipantIdentifier = "RECEIVER",
            Status = MessageStatus.Queued,
            CreatedAt = DateTimeOffset.UtcNow,
            QueuedAt = DateTimeOffset.UtcNow
        };
        _messages.Add(message);

        var result = await new GetMessageQueryHandler(_messages).Handle(new GetMessageQuery(message.Id), default);

        Assert.Equal(MessageDto.From(message), result);
        Assert.Equal((message.InvoiceId, message.CorrelationId, MessageStatus.Queued), (result.InvoiceId, result.CorrelationId, result.Status));
    }

    [Fact]
    public async Task GetMessage_Missing_ThrowsNotFound()
    {
        var exception = await Assert.ThrowsAsync<NotFoundException>(() =>
            new GetMessageQueryHandler(_messages).Handle(new GetMessageQuery(Guid.NewGuid()), default));

        Assert.Equal("Message was not found.", exception.Message);
    }
}
