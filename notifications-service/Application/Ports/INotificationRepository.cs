using NotificationsService.Domain;

namespace NotificationsService.Application.Ports;

public interface INotificationRepository
{
    Task AddAsync(Notification notification, CancellationToken cancellationToken);
    Task AddWithOutboxAsync(
        Notification notification,
        OutboxMessageData outboxMessage,
        CancellationToken cancellationToken);
    Task<List<Notification>> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken);
}
