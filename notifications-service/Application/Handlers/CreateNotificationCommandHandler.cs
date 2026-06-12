using System.Text.Json;
using System.Diagnostics;
using FinBank.Contracts.Events;
using NotificationsService.Application.Commands;
using NotificationsService.Application.Ports;
using NotificationsService.Domain;

namespace NotificationsService.Application.Handlers;

public class CreateNotificationCommandHandler(INotificationRepository repository)
{
    private const string Source = "notifications-service";
    private const string RoutingKey = "notifications.created";

    public async Task<Notification> HandleAsync(
        CreateNotificationCommand command,
        CancellationToken cancellationToken)
    {
        var notification = new Notification(command.UserId, command.Type, command.Payload);

        var message = command.Payload.TryGetValue("message", out var value)
            ? value
            : $"Notification of type {command.Type} was created.";

        var integrationEvent = new NotificationCreatedEventV1
        {
            EventId = Guid.NewGuid(),
            EventVersion = "1.0",
            OccurredAtUtc = DateTime.UtcNow,
            CorrelationId = command.Payload.GetValueOrDefault("correlationId")
                ?? command.Payload.GetValueOrDefault("traceId"),
            Source = Source,
            Payload = new NotificationCreatedPayloadV1
            {
                NotificationId = notification.Id,
                UserId = notification.UserId,
                Title = "Notification created",
                Message = message,
                Type = notification.Type.ToString()
            }
        };

        await repository.AddWithOutboxAsync(
            notification,
            new OutboxMessageData(
                integrationEvent.EventId,
                integrationEvent.EventType,
                integrationEvent.EventVersion,
                RoutingKey,
                JsonSerializer.Serialize(integrationEvent),
                integrationEvent.OccurredAtUtc,
                Activity.Current?.Id,
                Activity.Current?.TraceStateString),
            cancellationToken);

        return notification;
    }
}
