using Compass.Domain.Entities;

namespace Compass.Application.Abstractions.Persistence;

public interface IMessageRepository
{
    /// <summary>Read-only load for status queries.</summary>
    Task<Message?> GetByIdAsync(Guid messageId, CancellationToken cancellationToken);

    void Add(Message message);

    /// <summary>
    /// Ids of outbound messages that may be claimed now: queued, due retries, and processing claims whose lease expired.
    /// Oldest/due first, at most <paramref name="batchSize"/>.
    /// </summary>
    Task<IReadOnlyList<Guid>> GetEligibleOutboundMessageIdsAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken);

    /// <summary>Atomically claims the message if it is still eligible, stamping it with <paramref name="processingToken"/>.</summary>
    Task<MessageClaimResult> TryClaimAsync(
        Guid messageId,
        Guid processingToken,
        DateTimeOffset now,
        DateTimeOffset leaseUntil,
        CancellationToken cancellationToken);

    /// <summary>Tracked load of a message still owned by <paramref name="processingToken"/>, for the processing state update.</summary>
    Task<Message?> GetByIdForProcessingAsync(Guid messageId, Guid processingToken, CancellationToken cancellationToken);
}
