namespace Compass.Application.Abstractions.Persistence;

/// <summary>
/// Saves everything added through the repositories in one call. EF Core runs a single SaveChanges in one transaction,
/// so work spanning several repositories is persisted all-or-nothing.
/// </summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}
