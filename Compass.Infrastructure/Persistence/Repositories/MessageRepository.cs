using System.Linq.Expressions;
using Compass.Application.Abstractions.Persistence;
using Compass.Domain.Entities;
using Compass.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace Compass.Infrastructure.Persistence.Repositories;

public sealed class MessageRepository(CompassDbContext context) : IMessageRepository
{
    public Task<Message?> GetByIdAsync(Guid messageId, CancellationToken cancellationToken) =>
        context.Messages.AsNoTracking().FirstOrDefaultAsync(x => x.Id == messageId, cancellationToken);

    public void Add(Message message) => context.Messages.Add(message);

    public async Task<IReadOnlyList<Guid>> GetEligibleOutboundMessageIdsAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken) =>
        await context.Messages
            .AsNoTracking()
            .Where(m => m.Direction == MessageDirection.Outbound
                && (m.Status == MessageStatus.Queued
                    || (m.Status == MessageStatus.RetryPending && (m.NextRetryAt == null || m.NextRetryAt <= now))
                    || (m.Status == MessageStatus.Processing && m.ProcessingLeaseUntil != null && m.ProcessingLeaseUntil <= now)))
            .OrderBy(m => m.NextRetryAt ?? m.QueuedAt ?? m.CreatedAt)
            .ThenBy(m => m.CreatedAt)
            .ThenBy(m => m.Id)
            .Select(m => m.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

    public async Task<MessageClaimResult> TryClaimAsync(
        Guid messageId,
        Guid processingToken,
        DateTimeOffset now,
        DateTimeOffset leaseUntil,
        CancellationToken cancellationToken)
    {
        Expression<Func<SetPropertyCalls<Message>, SetPropertyCalls<Message>>> claim = setters => setters
            .SetProperty(m => m.Status, MessageStatus.Processing)
            .SetProperty(m => m.ProcessingToken, processingToken)
            .SetProperty(m => m.ProcessingStartedAt, now)
            .SetProperty(m => m.ProcessingLeaseUntil, leaseUntil)
            .SetProperty(m => m.NextRetryAt, (DateTimeOffset?)null);

        // Each claim is one conditional UPDATE: eligibility is re-checked by the database at update time,
        // so two workers can never both get an affected row for the same message.
        var claimed = await context.Messages
            .Where(m => m.Id == messageId
                && m.Direction == MessageDirection.Outbound
                && (m.Status == MessageStatus.Queued
                    || (m.Status == MessageStatus.RetryPending && (m.NextRetryAt == null || m.NextRetryAt <= now))))
            .ExecuteUpdateAsync(claim, cancellationToken);

        if (claimed == 1)
        {
            return MessageClaimResult.Claimed;
        }

        var reclaimed = await context.Messages
            .Where(m => m.Id == messageId
                && m.Direction == MessageDirection.Outbound
                && m.Status == MessageStatus.Processing
                && m.ProcessingLeaseUntil != null
                && m.ProcessingLeaseUntil <= now)
            .ExecuteUpdateAsync(claim, cancellationToken);

        return reclaimed == 1 ? MessageClaimResult.ReclaimedExpiredLease : MessageClaimResult.NotClaimed;
    }

    public Task<Message?> GetByIdForProcessingAsync(Guid messageId, Guid processingToken, CancellationToken cancellationToken) =>
        context.Messages.FirstOrDefaultAsync(m => m.Id == messageId && m.ProcessingToken == processingToken, cancellationToken);
}
