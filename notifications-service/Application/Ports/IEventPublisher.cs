using NotificationsService.Application.DTOs;

namespace NotificationsService.Application.Ports;

public interface IEventPublisher
{
    Task PublishNotificationCreatedAsync(
        NotificationCreatedEvent integrationEvent,
        CancellationToken cancellationToken);
}
