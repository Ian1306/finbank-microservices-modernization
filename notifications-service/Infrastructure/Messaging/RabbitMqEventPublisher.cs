using System.Text;
using NotificationsService.Application.Ports;
using Microsoft.Extensions.Options;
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

        await channel.BasicPublishAsync(
            exchange: _options.Exchange,
            routingKey: routingKey,
            mandatory: false,
            basicProperties: properties,
            body: body,
            cancellationToken: cancellationToken);
    }
}
