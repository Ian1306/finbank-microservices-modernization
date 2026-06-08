namespace AuditService.Application.Commands;

public record CreateAuditLogCommand(
    Guid UserId,
    string Action,
    string MetadataJson,
    string ProcessedEventId
);