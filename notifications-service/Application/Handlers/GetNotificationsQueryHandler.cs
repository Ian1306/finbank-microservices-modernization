using NotificationsService.Application.DTOs;
using NotificationsService.Application.Ports;
using NotificationsService.Application.Queries;

namespace NotificationsService.Application.Handlers;

public class GetNotificationsQueryHandler(INotificationRepository repository)
{
    public async Task<List<NotificationDto>> HandleAsync(
        GetNotificationsQuery query,
        CancellationToken cancellationToken)
    {
        var notifications = await repository.GetByUserIdAsync(query.UserId, cancellationToken);

        return notifications
            .Select(n => new NotificationDto(
                n.Id,
                n.UserId,
                n.Type.ToString(),
                n.Payload,
                n.CreatedAt))
            .ToList();
    }
}
