namespace AuditService.Infrastructure.Persistence;

public class ProcessedMessage
{
    public Guid Id { get; private set; }
    public Guid EventId { get; private set; }
    public string EventType { get; private set; } = string.Empty;
    public string Consumer { get; private set; } = string.Empty;
    public DateTime ProcessedAtUtc { get; private set; }

    private ProcessedMessage()
    {
    }

    public ProcessedMessage(Guid eventId, string eventType, string consumer)
    {
        Id = Guid.NewGuid();
        EventId = eventId;
        EventType = eventType;
        Consumer = consumer;
        ProcessedAtUtc = DateTime.UtcNow;
    }
}
