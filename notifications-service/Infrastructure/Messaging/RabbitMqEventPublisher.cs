using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using NotificationsService.Application.DTOs;
using NotificationsService.Application.Ports;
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
}

public class RabbitMqEventPublisher(IOptions<RabbitMqOptions> options) : IEventPublisher
{
    private readonly RabbitMqOptions _options = options.Value;

    public async Task PublishNotificationCreatedAsync(
        NotificationCreatedEvent integrationEvent,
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

        var json = JsonSerializer.Serialize(integrationEvent);
        var body = Encoding.UTF8.GetBytes(json);

        var properties = new BasicProperties
        {
            Persistent = true,
            MessageId = integrationEvent.EventId,
            Type = integrationEvent.EventType,
            Timestamp = new AmqpTimestamp(DateTimeOffset.UtcNow.ToUnixTimeSeconds())
        };

        await channel.BasicPublishAsync(
            exchange: _options.Exchange,
            routingKey: _options.RoutingKey,
            mandatory: false,
            basicProperties: properties,
            body: body,
            cancellationToken: cancellationToken);
    }
}
