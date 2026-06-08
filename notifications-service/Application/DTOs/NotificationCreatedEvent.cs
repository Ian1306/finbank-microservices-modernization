namespace NotificationsService.Application.DTOs;

public class NotificationCreatedEvent
{
    public string EventId { get; set; } = string.Empty;
    public string EventType { get; set; } = "NotificationCreated";
    public string Version { get; set; } = "1.0";
    public DateTime OccurredAt { get; set; }
    public string? TraceId { get; set; }
    public NotificationCreatedData Data { get; set; } = new();
}

public class NotificationCreatedData
{
    public Guid NotificationId { get; set; }
    public Guid UserId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
}
