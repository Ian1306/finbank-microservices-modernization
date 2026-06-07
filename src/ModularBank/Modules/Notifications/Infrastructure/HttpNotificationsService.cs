using System.Net.Http.Json;
using ModularBank.Modules.Notifications.Application;
using ModularBank.Modules.Notifications.Domain;

namespace ModularBank.Modules.Notifications.Infrastructure;

public class HttpNotificationsService(HttpClient httpClient) : INotificationsService
{
    public async Task SendAsync(
        Guid userId,
        NotificationType type,
        Dictionary<string, string> payload)
    {
        var response = await httpClient.PostAsJsonAsync("/internal/notifications", new
        {
            userId,
            type = type.ToString(),
            payload
        });

        response.EnsureSuccessStatusCode();
    }

    public Task<List<Notification>> GetForUserAsync(Guid userId)
    {
        throw new NotSupportedException(
            "Remote notifications reads are served by the gateway through notifications-service.");
    }
}
