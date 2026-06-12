using System.Text.Json.Serialization;

namespace FinBank.Contracts.Events;

public sealed class AuditLogCreatedEventV1 : IntegrationEventV1
{
    public const string Name = "AuditLogCreated";

    [JsonPropertyName("eventType")]
    public override string EventType => Name;

    [JsonPropertyName("payload")]
    public AuditLogCreatedPayloadV1 Payload { get; init; } = new();
}

public sealed class AuditLogCreatedPayloadV1
{
    [JsonPropertyName("auditLogId")]
    public Guid AuditLogId { get; init; }

    [JsonPropertyName("userId")]
    public Guid UserId { get; init; }

    [JsonPropertyName("action")]
    public string Action { get; init; } = string.Empty;

    [JsonPropertyName("metadataJson")]
    public string MetadataJson { get; init; } = "{}";

    [JsonPropertyName("processedEventId")]
    public string ProcessedEventId { get; init; } = string.Empty;
}
