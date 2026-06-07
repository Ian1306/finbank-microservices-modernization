using NotificationsService.Domain;

namespace NotificationsService.Application.Commands;

public record CreateNotificationCommand(
    Guid UserId,
    NotificationType Type,
    Dictionary<string, string> Payload);
