using Compass.Domain.Entities;

namespace Compass.Application.Abstractions.Persistence;

public interface IMessageRepository
{
    Task<Message?> GetByIdAsync(Guid messageId, CancellationToken cancellationToken);

    void Add(Message message);
}
