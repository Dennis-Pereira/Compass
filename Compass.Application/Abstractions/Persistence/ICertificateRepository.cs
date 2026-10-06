namespace Compass.Application.Abstractions.Persistence;

public interface ICertificateRepository
{
    Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken);
}
