using Microsoft.EntityFrameworkCore;
using NotificationsService.Application.Ports;
using NotificationsService.Domain;
using NotificationsService.Infrastructure.Persistence;

namespace NotificationsService.Infrastructure.Repositories;

public class EfNotificationRepository(NotificationsDbContext db) : INotificationRepository
{
    public async Task AddAsync(Notification notification, CancellationToken cancellationToken)
    {
        db.Notifications.Add(notification);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task AddWithOutboxAsync(
        Notification notification,
        OutboxMessageData outboxMessage,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.Notifications.Add(notification);
        db.OutboxMessages.Add(new OutboxMessage(
            outboxMessage.EventId,
            outboxMessage.EventType,
            outboxMessage.EventVersion,
            outboxMessage.RoutingKey,
            outboxMessage.PayloadJson,
            outboxMessage.OccurredAtUtc,
            outboxMessage.TraceParent,
            outboxMessage.TraceState));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<List<Notification>> GetByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        return await db.Notifications
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt)
            .ToListAsync(cancellationToken);
    }
}
