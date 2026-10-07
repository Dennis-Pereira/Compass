using Compass.Application.Abstractions.Persistence;
using Compass.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Compass.Infrastructure.Persistence.Repositories;

public sealed class MessageRepository(CompassDbContext context) : IMessageRepository
{
    public Task<Message?> GetByIdAsync(Guid messageId, CancellationToken cancellationToken) =>
        context.Messages.AsNoTracking().FirstOrDefaultAsync(x => x.Id == messageId, cancellationToken);

    public void Add(Message message) => context.Messages.Add(message);
}
