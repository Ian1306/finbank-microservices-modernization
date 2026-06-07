namespace NotificationsService.Domain;

public class Notification
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public NotificationType Type { get; private set; }
    public Dictionary<string, string> Payload { get; private set; } = new();
    public DateTime CreatedAt { get; private set; }

    private Notification() { }

    public Notification(Guid userId, NotificationType type, Dictionary<string, string> payload)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        Type = type;
        Payload = payload;
        CreatedAt = DateTime.UtcNow;
    }
}
