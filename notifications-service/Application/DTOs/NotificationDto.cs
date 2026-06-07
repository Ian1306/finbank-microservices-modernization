namespace NotificationsService.Application.DTOs;

public record NotificationDto(
    Guid Id,
    Guid UserId,
    string Type,
    Dictionary<string, string> Payload,
    DateTime CreatedAt);
