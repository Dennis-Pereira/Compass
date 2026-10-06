using Compass.Application.Abstractions.Persistence;
using Compass.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Compass.Infrastructure.Persistence.Repositories;

public sealed class ClientApplicationRepository(CompassDbContext context) : IClientApplicationRepository
{
    public Task<ClientApplication?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        context.ClientApplications.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public Task<bool> ExistsByCodeAsync(string code, CancellationToken cancellationToken) =>
        context.ClientApplications.AnyAsync(x => x.Code == code, cancellationToken);

    public void Add(ClientApplication clientApplication) => context.ClientApplications.Add(clientApplication);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => context.SaveChangesAsync(cancellationToken);
}
