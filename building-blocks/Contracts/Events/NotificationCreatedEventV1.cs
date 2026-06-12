using System.Text.Json.Serialization;

namespace FinBank.Contracts.Events;

public sealed class NotificationCreatedEventV1 : IntegrationEventV1
{
    public const string Name = "NotificationCreated";

    [JsonPropertyName("eventType")]
    public override string EventType => Name;

    [JsonPropertyName("payload")]
    public NotificationCreatedPayloadV1 Payload { get; init; } = new();
}

public sealed class NotificationCreatedPayloadV1
{
    [JsonPropertyName("notificationId")]
    public Guid NotificationId { get; init; }

    [JsonPropertyName("userId")]
    public Guid UserId { get; init; }

    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;

    [JsonPropertyName("message")]
    public string Message { get; init; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; init; } = string.Empty;
}
