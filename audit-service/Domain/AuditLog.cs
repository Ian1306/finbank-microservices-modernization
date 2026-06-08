namespace AuditService.Domain;

public class AuditLog
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string Action { get; private set; } = string.Empty;
    public string MetadataJson { get; private set; } = "{}";
    public string ProcessedEventId { get; private set; } = string.Empty;
    public DateTime CreatedAt { get; private set; }

    private AuditLog()
    {
    }

    public AuditLog(
        Guid userId,
        string action,
        string metadataJson,
        string processedEventId)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        Action = action;
        MetadataJson = metadataJson;
        ProcessedEventId = processedEventId;
        CreatedAt = DateTime.UtcNow;
    }
}