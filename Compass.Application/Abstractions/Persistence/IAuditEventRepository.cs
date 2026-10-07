using Compass.Domain.Entities;

namespace Compass.Application.Abstractions.Persistence;

public interface IAuditEventRepository
{
    void Add(AuditEvent auditEvent);
}
