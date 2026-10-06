using Compass.Application.Abstractions.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Compass.Infrastructure.Persistence.Repositories;

public sealed class CertificateRepository(CompassDbContext context) : ICertificateRepository
{
    public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken) =>
        context.Certificates.AnyAsync(x => x.Id == id, cancellationToken);
}
