using Compass.Application.Abstractions.Persistence;
using Compass.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Compass.Infrastructure.Persistence;

// IUnitOfWork is satisfied by DbContext.SaveChangesAsync(CancellationToken).
public class CompassDbContext(DbContextOptions<CompassDbContext> options) : DbContext(options), IUnitOfWork
{
    public DbSet<ClientApplication> ClientApplications => Set<ClientApplication>();
    public DbSet<Participant> Participants => Set<Participant>();
    public DbSet<ParticipantIdentifier> ParticipantIdentifiers => Set<ParticipantIdentifier>();
    public DbSet<ParticipantCapability> ParticipantCapabilities => Set<ParticipantCapability>();
    public DbSet<Certificate> Certificates => Set<Certificate>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<MessageAttempt> MessageAttempts => Set<MessageAttempt>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CompassDbContext).Assembly);
    }
}
