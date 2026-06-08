using System.Text;
using System.Text.Json;
using AuditService.Application.Commands;
using AuditService.Application.DTOs;
using AuditService.Application.Handlers;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace AuditService.Infrastructure.Messaging;

public class RabbitMqOptions
{
    public string HostName { get; set; } = "rabbitmq";
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = "bank";
    public string Password { get; set; } = "bank";
    public string Exchange { get; set; } = "finbank.events";
    public string Queue { get; set; } = "audit.notification-created";
    public string RoutingKey { get; set; } = "notifications.created";
}

public class RabbitMqNotificationCreatedConsumer(
    IServiceScopeFactory scopeFactory,
    IOptions<RabbitMqOptions> options,
    ILogger<RabbitMqNotificationCreatedConsumer> logger) : BackgroundService
{
    private readonly RabbitMqOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var factory = new ConnectionFactory
                {
                    HostName = _options.HostName,
                    Port = _options.Port,
                    UserName = _options.UserName,
                    Password = _options.Password
                };

                await using var connection = await factory.CreateConnectionAsync(stoppingToken);
                await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

                await channel.ExchangeDeclareAsync(
                    exchange: _options.Exchange,
                    type: ExchangeType.Topic,
                    durable: true,
                    cancellationToken: stoppingToken);

                await channel.QueueDeclareAsync(
                    queue: _options.Queue,
                    durable: true,
                    exclusive: false,
                    autoDelete: false,
                    cancellationToken: stoppingToken);

                await channel.QueueBindAsync(
                    queue: _options.Queue,
                    exchange: _options.Exchange,
                    routingKey: _options.RoutingKey,
                    cancellationToken: stoppingToken);

                await channel.BasicQosAsync(
                    prefetchSize: 0,
                    prefetchCount: 10,
                    global: false,
                    cancellationToken: stoppingToken);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, args) =>
                {
                    try
                    {
                        var json = Encoding.UTF8.GetString(args.Body.ToArray());
                        var integrationEvent = JsonSerializer.Deserialize<NotificationCreatedEvent>(
                            json,
                            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

                        if (integrationEvent is null)
                        {
                            await channel.BasicNackAsync(args.DeliveryTag, multiple: false, requeue: false);
                            return;
                        }

                        var metadata = JsonSerializer.Serialize(new
                        {
                            integrationEvent.EventType,
                            integrationEvent.Version,
                            integrationEvent.OccurredAt,
                            integrationEvent.TraceId,
                            integrationEvent.Data.NotificationId,
                            integrationEvent.Data.Title,
                            integrationEvent.Data.Message,
                            integrationEvent.Data.Type
                        });

                        using var scope = scopeFactory.CreateScope();
                        var handler = scope.ServiceProvider.GetRequiredService<CreateAuditLogCommandHandler>();

                        await handler.HandleAsync(
                            new CreateAuditLogCommand(
                                integrationEvent.Data.UserId,
                                "NOTIFICATION_CREATED",
                                metadata,
                                integrationEvent.EventId),
                            CancellationToken.None);

                        await channel.BasicAckAsync(args.DeliveryTag, multiple: false);
                    }
                    catch (Exception ex)
                    {
                        logger.LogError(ex, "Error processing NotificationCreatedEvent.");
                        await channel.BasicNackAsync(args.DeliveryTag, multiple: false, requeue: true);
                    }
                };

                await channel.BasicConsumeAsync(
                    queue: _options.Queue,
                    autoAck: false,
                    consumer: consumer,
                    cancellationToken: stoppingToken);

                logger.LogInformation("Consuming RabbitMQ queue {Queue}.", _options.Queue);
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "RabbitMQ consumer connection failed. Retrying in 5 seconds.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }
}
