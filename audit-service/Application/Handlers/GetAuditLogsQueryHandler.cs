using AuditService.Application.DTOs;
using AuditService.Application.Ports;
using AuditService.Application.Queries;

namespace AuditService.Application.Handlers;

public class GetAuditLogsQueryHandler
{
    private readonly IAuditLogRepository _repository;

    public GetAuditLogsQueryHandler(IAuditLogRepository repository)
    {
        _repository = repository;
    }

    public async Task<List<AuditLogDto>> HandleAsync(
        GetAuditLogsQuery query,
        CancellationToken cancellationToken)
    {
        var logs = await _repository.GetForUserAsync(query.UserId, cancellationToken);

        return logs.Select(x => new AuditLogDto(
            x.Id,
            x.UserId,
            x.Action,
            x.MetadataJson,
            x.ProcessedEventId,
            x.CreatedAt
        )).ToList();
    }
}