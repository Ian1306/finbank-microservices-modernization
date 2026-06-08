using System.Security.Claims;
using AuditService.Application.Handlers;
using AuditService.Application.Queries;
using Microsoft.AspNetCore.Mvc;

namespace AuditService.Api;

public static class AuditEndpoints
{
    public static IEndpointRouteBuilder MapAuditEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/audit", async (
            ClaimsPrincipal user,
            [FromServices] GetAuditLogsQueryHandler handler,
            CancellationToken cancellationToken) =>
        {
            var userIdValue =
                user.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? user.FindFirstValue("sub");

            if (!Guid.TryParse(userIdValue, out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await handler.HandleAsync(
                new GetAuditLogsQuery(userId),
                cancellationToken);

            return Results.Ok(result);
        })
        .RequireAuthorization();

        return app;
    }
}