using NotificationsService.Application.Commands;
using NotificationsService.Application.DTOs;
using NotificationsService.Application.Ports;
using NotificationsService.Domain;

namespace NotificationsService.Application.Handlers;

public class CreateNotificationCommandHandler(
    INotificationRepository repository,
    IEventPublisher eventPublisher)
{
    public async Task<Notification> HandleAsync(
        CreateNotificationCommand command,
        CancellationToken cancellationToken)
    {
        var notification = new Notification(command.UserId, command.Type, command.Payload);
        await repository.AddAsync(notification, cancellationToken);

        var message = command.Payload.TryGetValue("message", out var value)
            ? value
            : $"Notification of type {command.Type} was created.";

        await eventPublisher.PublishNotificationCreatedAsync(
            new NotificationCreatedEvent
            {
                EventId = Guid.NewGuid().ToString(),
                EventType = "NotificationCreated",
                Version = "1.0",
                OccurredAt = DateTime.UtcNow,
                TraceId = command.Payload.GetValueOrDefault("traceId"),
                Data = new NotificationCreatedData
                {
                    NotificationId = notification.Id,
                    UserId = notification.UserId,
                    Title = "Notification created",
                    Message = message,
                    Type = notification.Type.ToString()
                }
            },
            cancellationToken);

        return notification;
    }
}
