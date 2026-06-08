namespace AuditService.Application.DTOs;

public record AuditLogDto(
    Guid Id,
    Guid UserId,
    string Action,
    string MetadataJson,
    string ProcessedEventId,
    DateTime CreatedAt
);
