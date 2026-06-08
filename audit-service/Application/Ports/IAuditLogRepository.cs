using AuditService.Domain;

namespace AuditService.Application.Ports;

public interface IAuditLogRepository
{
    Task<bool> ExistsByProcessedEventIdAsync(string processedEventId, CancellationToken cancellationToken);
    Task AddAsync(AuditLog auditLog, CancellationToken cancellationToken);
    Task<List<AuditLog>> GetForUserAsync(Guid userId, CancellationToken cancellationToken);
}