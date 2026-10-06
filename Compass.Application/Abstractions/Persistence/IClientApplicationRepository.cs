using Compass.Domain.Entities;

namespace Compass.Application.Abstractions.Persistence;

public interface IClientApplicationRepository
{
    Task<ClientApplication?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> ExistsByCodeAsync(string code, CancellationToken cancellationToken);

    void Add(ClientApplication clientApplication);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
