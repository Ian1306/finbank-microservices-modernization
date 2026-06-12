using System.Text;
using System.Diagnostics;
using NotificationsService.Infrastructure.Observability;
using NotificationsService.Application.Ports;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Context.Propagation;
using RabbitMQ.Client;

namespace NotificationsService.Infrastructure.Messaging;

public class RabbitMqOptions
{
    public string HostName { get; set; } = "rabbitmq";
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = "bank";
    public string Password { get; set; } = "bank";
    public string Exchange { get; set; } = "finbank.events";
    public string RoutingKey { get; set; } = "notifications.created";
    public int OutboxBatchSize { get; set; } = 20;
    public int OutboxPollingSeconds { get; set; } = 5;
}

public class RabbitMqEventPublisher(IOptions<RabbitMqOptions> options) : IEventPublisher
{
    private readonly RabbitMqOptions _options = options.Value;

    public async Task PublishAsync(
        string eventId,
        string eventType,
        string payloadJson,
        string routingKey,
        IReadOnlyDictionary<string, string?> headers,
        CancellationToken cancellationToken)
    {
        var parentContext = Propagators.DefaultTextMapPropagator.Extract(
            default,
            headers,
            static (carrier, key) =>
                carrier.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
                    ? [value]
                    : []);

        using var activity = FinBankObservability.ActivitySource.StartActivity(
            $"rabbitmq publish {eventType}",
            ActivityKind.Producer,
            parentContext.ActivityContext);

        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.destination.name", _options.Exchange);
        activity?.SetTag("messaging.rabbitmq.routing_key", routingKey);
        activity?.SetTag("messaging.message.id", eventId);
        activity?.SetTag("event.type", eventType);

        var factory = new ConnectionFactory
        {
            HostName = _options.HostName,
            Port = _options.Port,
            UserName = _options.UserName,
            Password = _options.Password
        };

        await using var connection = await factory.CreateConnectionAsync(cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);

        await channel.ExchangeDeclareAsync(
            exchange: _options.Exchange,
            type: ExchangeType.Topic,
            durable: true,
            cancellationToken: cancellationToken);

        var body = Encoding.UTF8.GetBytes(payloadJson);

        var properties = new BasicProperties
        {
            Persistent = true,
            MessageId = eventId,
            Type = eventType,
            Timestamp = new AmqpTimestamp(DateTimeOffset.UtcNow.ToUnixTimeSeconds()),
            Headers = headers.ToDictionary(x => x.Key, x => (object?)x.Value)
        };

        Propagators.DefaultTextMapPropagator.Inject(
            new PropagationContext(activity?.Context ?? Activity.Current?.Context ?? default, Baggage.Current),
            properties.Headers,
            static (carrier, key, value) => carrier[key] = value);

        await channel.BasicPublishAsync(
            exchange: _options.Exchange,
            routingKey: routingKey,
            mandatory: false,
            basicProperties: properties,
            body: body,
            cancellationToken: cancellationToken);

        FinBankObservability.BrokerMessagesPublished.Add(
            1,
            [new KeyValuePair<string, object?>("event.type", eventType)]);
    }
}
