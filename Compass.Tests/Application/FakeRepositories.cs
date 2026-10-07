using Compass.Application.Abstractions.Persistence;
using Compass.Domain.Entities;
using Compass.Domain.Enums;

namespace Compass.Tests.Application;

// In-memory stand-ins for the repositories. Comparisons are case-insensitive like SQL Server's default collation.

public sealed class FakeClientApplicationRepository : IClientApplicationRepository
{
    public List<ClientApplication> Items { get; } = [];
    public int SaveCount { get; private set; }

    public Task<ClientApplication?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Items.FirstOrDefault(x => x.Id == id));

    public Task<bool> ExistsByCodeAsync(string code, CancellationToken cancellationToken) =>
        Task.FromResult(Items.Any(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase)));

    public void Add(ClientApplication clientApplication) => Items.Add(clientApplication);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.CompletedTask;
    }

    public ClientApplication Seed(bool isActive = true)
    {
        var clientApplication = new ClientApplication
        {
            Id = Guid.NewGuid(),
            Name = "Invoice Platform",
            Code = "INVOICE_PLATFORM",
            IsActive = isActive,
            CreatedAt = DateTimeOffset.UtcNow
        };

        Items.Add(clientApplication);
        return clientApplication;
    }
}

public sealed class FakeParticipantRepository : IParticipantRepository
{
    public List<Participant> Items { get; } = [];
    public int SaveCount { get; private set; }

    public Task<Participant?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Items.FirstOrDefault(x => x.Id == id));

    public Task<Participant?> GetByIdWithDetailsAsync(Guid id, CancellationToken cancellationToken) =>
        GetByIdAsync(id, cancellationToken);

    public Task<bool> IdentifierExistsAsync(string scheme, string value, CancellationToken cancellationToken) =>
        Task.FromResult(Items.SelectMany(x => x.Identifiers).Any(x =>
            string.Equals(x.Scheme, scheme, StringComparison.OrdinalIgnoreCase)
            && string.Equals(x.Value, value, StringComparison.OrdinalIgnoreCase)));

    public Task<bool> CapabilityExistsAsync(
        Guid participantId,
        string documentType,
        string processId,
        string transportProfile,
        CancellationToken cancellationToken) =>
        Task.FromResult(Items.SelectMany(x => x.Capabilities).Any(x =>
            x.ParticipantId == participantId
            && string.Equals(x.DocumentType, documentType, StringComparison.OrdinalIgnoreCase)
            && string.Equals(x.ProcessId, processId, StringComparison.OrdinalIgnoreCase)
            && string.Equals(x.TransportProfile, transportProfile, StringComparison.OrdinalIgnoreCase)));

    public void Add(Participant participant) => Items.Add(participant);

    public void AddCapability(ParticipantCapability capability) =>
        Items.Single(x => x.Id == capability.ParticipantId).Capabilities.Add(capability);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.CompletedTask;
    }

    public Participant Seed(Guid clientApplicationId, bool isActive = true)
    {
        var participant = new Participant
        {
            Id = Guid.NewGuid(),
            ClientApplicationId = clientApplicationId,
            Name = "ABC Company",
            IsActive = isActive,
            CreatedAt = DateTimeOffset.UtcNow
        };

        participant.Identifiers.Add(new ParticipantIdentifier
        {
            Id = Guid.NewGuid(),
            ParticipantId = participant.Id,
            Scheme = "SCHEME",
            Value = "EXISTING_VALUE",
            IsPrimary = true,
            CreatedAt = DateTimeOffset.UtcNow
        });

        Items.Add(participant);
        return participant;
    }
}

public sealed class FakeCertificateRepository : ICertificateRepository
{
    public HashSet<Guid> Ids { get; } = [];

    public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Ids.Contains(id));
}

// Invoice, message and audit fakes only stage additions; FakeUnitOfWork records the single save.

public sealed class FakeInvoiceRepository : IInvoiceRepository
{
    public List<Invoice> Items { get; } = [];

    public Task<bool> ExistsByExternalInvoiceIdAsync(Guid clientApplicationId, string externalInvoiceId, CancellationToken cancellationToken) =>
        Task.FromResult(Items.Any(x =>
            x.ClientApplicationId == clientApplicationId
            && string.Equals(x.ExternalInvoiceId, externalInvoiceId, StringComparison.OrdinalIgnoreCase)));

    public Task<Invoice?> GetByIdAsync(Guid invoiceId, CancellationToken cancellationToken) =>
        Task.FromResult(Items.FirstOrDefault(x => x.Id == invoiceId));

    public void Add(Invoice invoice) => Items.Add(invoice);
}

public sealed class FakeMessageRepository : IMessageRepository
{
    public List<Message> Items { get; } = [];

    public Task<Message?> GetByIdAsync(Guid messageId, CancellationToken cancellationToken) =>
        Task.FromResult(Items.FirstOrDefault(x => x.Id == messageId));

    public void Add(Message message) => Items.Add(message);

    // Worker operations mirror the real eligibility rules in memory and count calls so tests can assert nothing was touched.
    public int EligibleQueryCount { get; private set; }
    public int ClaimAttemptCount { get; private set; }

    public Task<IReadOnlyList<Guid>> GetEligibleOutboundMessageIdsAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
    {
        EligibleQueryCount++;
        IReadOnlyList<Guid> ids = Items
            .Where(m => IsClaimable(m, now) || IsExpiredClaim(m, now))
            .OrderBy(m => m.NextRetryAt ?? m.QueuedAt ?? m.CreatedAt)
            .Select(m => m.Id)
            .Take(batchSize)
            .ToList();
        return Task.FromResult(ids);
    }

    public Task<MessageClaimResult> TryClaimAsync(Guid messageId, Guid processingToken, DateTimeOffset now, DateTimeOffset leaseUntil, CancellationToken cancellationToken)
    {
        ClaimAttemptCount++;
        var message = Items.FirstOrDefault(m => m.Id == messageId);
        var result = message is null ? MessageClaimResult.NotClaimed
            : IsClaimable(message, now) ? MessageClaimResult.Claimed
            : IsExpiredClaim(message, now) ? MessageClaimResult.ReclaimedExpiredLease
            : MessageClaimResult.NotClaimed;

        if (result != MessageClaimResult.NotClaimed)
        {
            message!.Status = MessageStatus.Processing;
            message.ProcessingToken = processingToken;
            message.ProcessingStartedAt = now;
            message.ProcessingLeaseUntil = leaseUntil;
            message.NextRetryAt = null;
        }

        return Task.FromResult(result);
    }

    public Task<Message?> GetByIdForProcessingAsync(Guid messageId, Guid processingToken, CancellationToken cancellationToken) =>
        Task.FromResult(Items.FirstOrDefault(m => m.Id == messageId && m.ProcessingToken == processingToken));

    private static bool IsClaimable(Message m, DateTimeOffset now) =>
        m.Direction == MessageDirection.Outbound
        && (m.Status == MessageStatus.Queued || (m.Status == MessageStatus.RetryPending && (m.NextRetryAt == null || m.NextRetryAt <= now)));

    private static bool IsExpiredClaim(Message m, DateTimeOffset now) =>
        m.Direction == MessageDirection.Outbound && m.Status == MessageStatus.Processing && m.ProcessingLeaseUntil <= now;

    public Message SeedQueued(int retryCount = 0, MessageStatus status = MessageStatus.Queued)
    {
        var message = new Message
        {
            Id = Guid.NewGuid(),
            InvoiceId = Guid.NewGuid(),
            CorrelationId = Guid.NewGuid(),
            Direction = MessageDirection.Outbound,
            Environment = CompassEnvironment.Test,
            SenderParticipantIdentifier = "SENDER-VALUE",
            ReceiverParticipantIdentifier = "RECEIVER-VALUE",
            Status = status,
            RetryCount = retryCount,
            CreatedAt = DateTimeOffset.UnixEpoch,
            QueuedAt = DateTimeOffset.UnixEpoch
        };
        Items.Add(message);
        return message;
    }
}

public sealed class FakeAuditEventRepository : IAuditEventRepository
{
    public List<AuditEvent> Items { get; } = [];

    public void Add(AuditEvent auditEvent) => Items.Add(auditEvent);
}

public sealed class FakeUnitOfWork : IUnitOfWork
{
    public int SaveCount { get; private set; }

    /// <summary>When set, saving throws this instead (e.g. a concurrency conflict).</summary>
    public Exception? ExceptionOnSave { get; set; }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken)
    {
        if (ExceptionOnSave is not null)
        {
            throw ExceptionOnSave;
        }

        SaveCount++;
        return Task.FromResult(0);
    }
}
