namespace NotificationsService.Application.Ports;

public record OutboxMessageData(
    Guid EventId,
    string EventType,
    string EventVersion,
    string RoutingKey,
    string PayloadJson,
    DateTime OccurredAtUtc,
    string? TraceParent,
    string? TraceState);
