using Compass.Domain.Entities;

namespace Compass.Application.Abstractions.Persistence;

public interface IParticipantRepository
{
    /// <summary>Participant only, without identifiers or capabilities.</summary>
    Task<Participant?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Participant with its identifiers and capabilities.</summary>
    Task<Participant?> GetByIdWithDetailsAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> IdentifierExistsAsync(string scheme, string value, CancellationToken cancellationToken);

    Task<bool> CapabilityExistsAsync(
        Guid participantId,
        string documentType,
        string processId,
        string transportProfile,
        CancellationToken cancellationToken);

    /// <summary>Adds the participant together with its identifiers.</summary>
    void Add(Participant participant);

    void AddCapability(ParticipantCapability capability);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
