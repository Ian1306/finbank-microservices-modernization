using System.ComponentModel.DataAnnotations;
using NotificationsService.Domain;

namespace NotificationsService.Application.DTOs;

public record CreateNotificationRequest(
    [Required] Guid UserId,
    [Required] NotificationType Type,
    [Required] Dictionary<string, string> Payload);
