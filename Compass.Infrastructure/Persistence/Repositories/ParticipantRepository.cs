using Compass.Application.Abstractions.Persistence;
using Compass.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Compass.Infrastructure.Persistence.Repositories;

public sealed class ParticipantRepository(CompassDbContext context) : IParticipantRepository
{
    public Task<Participant?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        context.Participants.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public Task<Participant?> GetByIdWithDetailsAsync(Guid id, CancellationToken cancellationToken) =>
        context.Participants
            .AsNoTracking()
            .Include(x => x.Identifiers)
            .Include(x => x.Capabilities)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public Task<bool> IdentifierExistsAsync(string scheme, string value, CancellationToken cancellationToken) =>
        context.ParticipantIdentifiers.AnyAsync(x => x.Scheme == scheme && x.Value == value, cancellationToken);

    public Task<bool> CapabilityExistsAsync(
        Guid participantId,
        string documentType,
        string processId,
        string transportProfile,
        CancellationToken cancellationToken) =>
        context.ParticipantCapabilities.AnyAsync(
            x => x.ParticipantId == participantId
                && x.DocumentType == documentType
                && x.ProcessId == processId
                && x.TransportProfile == transportProfile,
            cancellationToken);

    // Add marks the whole graph (participant + identifiers) as new.
    public void Add(Participant participant) => context.Participants.Add(participant);

    // Added directly rather than via a participant navigation: a new child with a preset Guid key
    // discovered through a tracked parent would be treated as an existing row.
    public void AddCapability(ParticipantCapability capability) => context.ParticipantCapabilities.Add(capability);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => context.SaveChangesAsync(cancellationToken);
}
