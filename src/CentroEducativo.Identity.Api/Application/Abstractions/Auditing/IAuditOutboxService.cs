using CentroEducativo.Identity.Api.Application.Auditing;

namespace CentroEducativo.Identity.Api.Application.Abstractions.Auditing;

public interface IAuditOutboxService
{
    void Enqueue(AuditEvent auditEvent);
}