using AuditService.Application.Commands;
using AuditService.Application.Ports;
using AuditService.Domain;

namespace AuditService.Application.Handlers;

public class CreateAuditLogCommandHandler
{
    private readonly IAuditLogRepository _repository;

    public CreateAuditLogCommandHandler(IAuditLogRepository repository)
    {
        _repository = repository;
    }

    public async Task HandleAsync(CreateAuditLogCommand command, CancellationToken cancellationToken)
    {
        var alreadyProcessed = await _repository.ExistsByProcessedEventIdAsync(
            command.ProcessedEventId,
            cancellationToken);

        if (alreadyProcessed)
        {
            return;
        }

        var auditLog = new AuditLog(
            command.UserId,
            command.Action,
            command.MetadataJson,
            command.ProcessedEventId);

        await _repository.AddAsync(auditLog, cancellationToken);
    }
}