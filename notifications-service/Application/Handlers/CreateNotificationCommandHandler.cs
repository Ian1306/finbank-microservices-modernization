using NotificationsService.Application.Commands;
using NotificationsService.Application.Ports;
using NotificationsService.Domain;

namespace NotificationsService.Application.Handlers;

public class CreateNotificationCommandHandler(INotificationRepository repository)
{
    public async Task<Notification> HandleAsync(
        CreateNotificationCommand command,
        CancellationToken cancellationToken)
    {
        var notification = new Notification(command.UserId, command.Type, command.Payload);
        await repository.AddAsync(notification, cancellationToken);
        return notification;
    }
}
