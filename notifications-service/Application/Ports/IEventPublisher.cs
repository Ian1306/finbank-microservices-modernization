namespace NotificationsService.Application.Ports;

public interface IEventPublisher
{
    Task PublishAsync(
        string eventId,
        string eventType,
        string payloadJson,
        string routingKey,
        IReadOnlyDictionary<string, string?> headers,
        CancellationToken cancellationToken);
}
