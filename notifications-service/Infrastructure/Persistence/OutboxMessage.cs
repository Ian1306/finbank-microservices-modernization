namespace NotificationsService.Infrastructure.Persistence;

public class OutboxMessage
{
    public Guid Id { get; private set; }
    public Guid EventId { get; private set; }
    public string EventType { get; private set; } = string.Empty;
    public string EventVersion { get; private set; } = string.Empty;
    public string RoutingKey { get; private set; } = string.Empty;
    public string PayloadJson { get; private set; } = string.Empty;
    public string? TraceParent { get; private set; }
    public string? TraceState { get; private set; }
    public DateTime OccurredAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? PublishedAtUtc { get; private set; }
    public int PublishAttempts { get; private set; }
    public string? LastError { get; private set; }

    private OutboxMessage()
    {
    }

    public OutboxMessage(
        Guid eventId,
        string eventType,
        string eventVersion,
        string routingKey,
        string payloadJson,
        DateTime occurredAtUtc,
        string? traceParent,
        string? traceState)
    {
        Id = Guid.NewGuid();
        EventId = eventId;
        EventType = eventType;
        EventVersion = eventVersion;
        RoutingKey = routingKey;
        PayloadJson = payloadJson;
        TraceParent = traceParent;
        TraceState = traceState;
        OccurredAtUtc = occurredAtUtc;
        CreatedAtUtc = DateTime.UtcNow;
    }

    public void MarkPublished()
    {
        PublishedAtUtc = DateTime.UtcNow;
        LastError = null;
    }

    public void MarkPublishFailed(string error)
    {
        PublishAttempts++;
        LastError = error.Length > 1000 ? error[..1000] : error;
    }
}
