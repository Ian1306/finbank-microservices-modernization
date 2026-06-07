using NotificationsService.Application.Commands;
using NotificationsService.Application.DTOs;
using NotificationsService.Application.Handlers;
using NotificationsService.Application.Queries;
using System.Security.Claims;

namespace NotificationsService.Api;

public static class NotificationsEndpoints
{
    public static void MapNotificationsEndpoints(this WebApplication app)
    {
        app.MapGet("/notifications", async (
            ClaimsPrincipal user,
            GetNotificationsQueryHandler handler,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetUserId(user, out var userId))
                return Results.Unauthorized();

            var query = new GetNotificationsQuery(userId);
            var notifications = await handler.HandleAsync(query, cancellationToken);
            return Results.Ok(notifications);
        }).RequireAuthorization();

        app.MapPost("/internal/notifications", async (
            CreateNotificationRequest request,
            CreateNotificationCommandHandler handler,
            CancellationToken cancellationToken) =>
        {
            var command = new CreateNotificationCommand(
                request.UserId,
                request.Type,
                request.Payload);

            var notification = await handler.HandleAsync(command, cancellationToken);
            return Results.Created($"/notifications/{notification.Id}", new
            {
                notification.Id,
                notification.UserId,
                Type = notification.Type.ToString(),
                notification.Payload,
                notification.CreatedAt
            });
        });
    }

    private static bool TryGetUserId(ClaimsPrincipal user, out Guid userId)
    {
        var raw = user.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? user.FindFirstValue("sub");
        return Guid.TryParse(raw, out userId);
    }
}
