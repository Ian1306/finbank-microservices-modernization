using AuditService.Application.Ports;
using AuditService.Domain;
using AuditService.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AuditService.Infrastructure.Repositories;

public class EfAuditLogRepository : IAuditLogRepository
{
    private readonly AuditDbContext _dbContext;

    public EfAuditLogRepository(AuditDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<bool> ExistsByProcessedEventIdAsync(
        string processedEventId,
        CancellationToken cancellationToken)
    {
        return _dbContext.AuditLogs
            .AnyAsync(x => x.ProcessedEventId == processedEventId, cancellationToken);
    }

    public async Task AddAsync(AuditLog auditLog, CancellationToken cancellationToken)
    {
        _dbContext.AuditLogs.Add(auditLog);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task<List<AuditLog>> GetForUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        return _dbContext.AuditLogs
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
    }
}