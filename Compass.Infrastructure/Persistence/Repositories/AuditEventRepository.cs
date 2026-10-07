using Compass.Application.Abstractions.Persistence;
using Compass.Domain.Entities;

namespace Compass.Infrastructure.Persistence.Repositories;

public sealed class AuditEventRepository(CompassDbContext context) : IAuditEventRepository
{
    public void Add(AuditEvent auditEvent) => context.AuditEvents.Add(auditEvent);
}
