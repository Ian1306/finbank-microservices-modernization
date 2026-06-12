using System.Text.Json.Serialization;

namespace FinBank.Contracts.Events;

public abstract class IntegrationEventV1
{
    [JsonPropertyName("eventId")]
    public Guid EventId { get; init; }

    [JsonPropertyName("eventType")]
    public abstract string EventType { get; }

    [JsonPropertyName("eventVersion")]
    public string EventVersion { get; init; } = "1.0";

    [JsonPropertyName("occurredAtUtc")]
    public DateTime OccurredAtUtc { get; init; }

    [JsonPropertyName("correlationId")]
    public string? CorrelationId { get; init; }

    [JsonPropertyName("source")]
    public string Source { get; init; } = string.Empty;
}
