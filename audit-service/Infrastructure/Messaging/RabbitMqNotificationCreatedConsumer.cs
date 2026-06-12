using System.Text;
using System.Text.Json;
using System.Diagnostics;
using AuditService.Infrastructure.Persistence;
using AuditService.Application.Commands;
using AuditService.Application.Handlers;
using AuditService.Infrastructure.Observability;
using FinBank.Contracts.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Context.Propagation;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Serilog.Context;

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
    public string DeadLetterExchange { get; set; } = "finbank.events.dlx";
    public string DeadLetterQueue { get; set; } = "audit.notification-created.dlq";
    public string DeadLetterRoutingKey { get; set; } = "notifications.created.dead";
    public int MaxRetryAttempts { get; set; } = 3;
    public int RetryBaseDelayMilliseconds { get; set; } = 1000;
}

public class RabbitMqNotificationCreatedConsumer(
    IServiceScopeFactory scopeFactory,
    IOptions<RabbitMqOptions> options,
    ILogger<RabbitMqNotificationCreatedConsumer> logger) : BackgroundService
{
    private const string ConsumerName = "audit-service.notification-created";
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

                await channel.ExchangeDeclareAsync(
                    exchange: _options.DeadLetterExchange,
                    type: ExchangeType.Direct,
                    durable: true,
                    cancellationToken: stoppingToken);

                await channel.QueueDeclareAsync(
                    queue: _options.Queue,
                    durable: true,
                    exclusive: false,
                    autoDelete: false,
                    cancellationToken: stoppingToken);

                await channel.QueueDeclareAsync(
                    queue: _options.DeadLetterQueue,
                    durable: true,
                    exclusive: false,
                    autoDelete: false,
                    cancellationToken: stoppingToken);

                await channel.QueueBindAsync(
                    queue: _options.Queue,
                    exchange: _options.Exchange,
                    routingKey: _options.RoutingKey,
                    cancellationToken: stoppingToken);

                await channel.QueueBindAsync(
                    queue: _options.DeadLetterQueue,
                    exchange: _options.DeadLetterExchange,
                    routingKey: _options.DeadLetterRoutingKey,
                    cancellationToken: stoppingToken);

                await channel.BasicQosAsync(
                    prefetchSize: 0,
                    prefetchCount: 10,
                    global: false,
                    cancellationToken: stoppingToken);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, args) =>
                {
                    var parentContext = Propagators.DefaultTextMapPropagator.Extract(
                        default,
                        args,
                        static (carrier, key) => TryGetHeader(carrier, key));

                    using var activity = FinBankObservability.ActivitySource.StartActivity(
                        "rabbitmq consume NotificationCreated",
                        ActivityKind.Consumer,
                        parentContext.ActivityContext);

                    activity?.SetTag("messaging.system", "rabbitmq");
                    activity?.SetTag("messaging.destination.name", _options.Queue);
                    activity?.SetTag("messaging.rabbitmq.routing_key", args.RoutingKey);
                    activity?.SetTag("messaging.message.id", args.BasicProperties.MessageId);

                    using var traceScope = LogContext.PushProperty("TraceId", Activity.Current?.TraceId.ToString());
                    using var spanScope = LogContext.PushProperty("SpanId", Activity.Current?.SpanId.ToString());
                    using var correlationScope = LogContext.PushProperty(
                        "CorrelationId",
                        TryGetHeader(args, "correlationId").FirstOrDefault());

                    try
                    {
                        var json = Encoding.UTF8.GetString(args.Body.ToArray());
                        var integrationEvent = JsonSerializer.Deserialize<NotificationCreatedEventV1>(
                            json,
                            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

                        if (integrationEvent is null)
                        {
                            await PublishToDeadLetterAsync(channel, args, "invalid-json", stoppingToken);
                            await channel.BasicAckAsync(args.DeliveryTag, multiple: false, stoppingToken);
                            return;
                        }

                        if (integrationEvent.EventType != NotificationCreatedEventV1.Name ||
                            integrationEvent.EventVersion != "1.0" ||
                            integrationEvent.EventId == Guid.Empty)
                        {
                            activity?.SetTag("event.type", integrationEvent.EventType);
                            await PublishToDeadLetterAsync(channel, args, "invalid-contract", stoppingToken);
                            await channel.BasicAckAsync(args.DeliveryTag, multiple: false, stoppingToken);
                            return;
                        }

                        using var scope = scopeFactory.CreateScope();
                        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();

                        activity?.SetTag("event.id", integrationEvent.EventId.ToString());
                        activity?.SetTag("event.type", integrationEvent.EventType);
                        activity?.SetTag("event.version", integrationEvent.EventVersion);
                        activity?.SetTag("correlation.id", integrationEvent.CorrelationId);

                        var alreadyProcessed = await db.ProcessedMessages.AnyAsync(
                            x => x.EventId == integrationEvent.EventId && x.Consumer == ConsumerName,
                            stoppingToken);

                        if (alreadyProcessed)
                        {
                            FinBankObservability.BrokerMessagesDuplicated.Add(
                                1,
                                [new KeyValuePair<string, object?>("event.type", integrationEvent.EventType)]);
                            logger.LogInformation(
                                "Evento duplicado ignorado por idempotencia. EventId={EventId} EventType={EventType}",
                                integrationEvent.EventId,
                                integrationEvent.EventType);
                            await channel.BasicAckAsync(args.DeliveryTag, multiple: false, stoppingToken);
                            return;
                        }

                        var metadata = JsonSerializer.Serialize(new
                        {
                            integrationEvent.EventType,
                            integrationEvent.EventVersion,
                            integrationEvent.OccurredAtUtc,
                            integrationEvent.CorrelationId,
                            integrationEvent.Source,
                            integrationEvent.Payload.NotificationId,
                            integrationEvent.Payload.Title,
                            integrationEvent.Payload.Message,
                            integrationEvent.Payload.Type
                        });

                        var handler = scope.ServiceProvider.GetRequiredService<CreateAuditLogCommandHandler>();
                        await using var transaction = await db.Database.BeginTransactionAsync(stoppingToken);

                        await handler.HandleAsync(
                            new CreateAuditLogCommand(
                                integrationEvent.Payload.UserId,
                                "NOTIFICATION_CREATED",
                                metadata,
                                integrationEvent.EventId.ToString()),
                            stoppingToken);

                        db.ProcessedMessages.Add(new ProcessedMessage(
                            integrationEvent.EventId,
                            integrationEvent.EventType,
                            ConsumerName));
                        await db.SaveChangesAsync(stoppingToken);
                        await transaction.CommitAsync(stoppingToken);

                        logger.LogInformation(
                            "Evento consumido correctamente. EventId={EventId} EventType={EventType}",
                            integrationEvent.EventId,
                            integrationEvent.EventType);

                        FinBankObservability.BrokerMessagesProcessed.Add(
                            1,
                            [new KeyValuePair<string, object?>("event.type", integrationEvent.EventType)]);

                        await channel.BasicAckAsync(args.DeliveryTag, multiple: false, stoppingToken);
                    }
                    catch (Exception ex)
                    {
                        await HandleProcessingFailureAsync(channel, args, ex, stoppingToken);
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

    private async Task HandleProcessingFailureAsync(
        IChannel channel,
        BasicDeliverEventArgs args,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var nextAttempt = GetRetryAttempt(args) + 1;

        if (nextAttempt > _options.MaxRetryAttempts)
        {
            logger.LogError(
                exception,
                "Evento fallido enviado a DLQ luego de {Attempts} intentos. MessageId={MessageId}",
                _options.MaxRetryAttempts,
                args.BasicProperties.MessageId);

            await PublishToDeadLetterAsync(channel, args, exception.Message, cancellationToken);
            await channel.BasicAckAsync(args.DeliveryTag, multiple: false, cancellationToken);
            return;
        }

        var delay = TimeSpan.FromMilliseconds(
            _options.RetryBaseDelayMilliseconds * Math.Pow(2, nextAttempt - 1));

        logger.LogWarning(
            exception,
            "Retry ejecutado para evento. Attempt={Attempt}/{MaxAttempts} DelayMs={DelayMs} MessageId={MessageId}",
            nextAttempt,
            _options.MaxRetryAttempts,
            delay.TotalMilliseconds,
            args.BasicProperties.MessageId);

        FinBankObservability.BrokerRetries.Add(1);
        await Task.Delay(delay, cancellationToken);
        await RepublishForRetryAsync(channel, args, nextAttempt, cancellationToken);
        await channel.BasicAckAsync(args.DeliveryTag, multiple: false, cancellationToken);
    }

    private async Task RepublishForRetryAsync(
        IChannel channel,
        BasicDeliverEventArgs args,
        int retryAttempt,
        CancellationToken cancellationToken)
    {
        var properties = CreateRetryProperties(args, retryAttempt);

        await channel.BasicPublishAsync(
            exchange: _options.Exchange,
            routingKey: _options.RoutingKey,
            mandatory: false,
            basicProperties: properties,
            body: args.Body,
            cancellationToken: cancellationToken);

        FinBankObservability.BrokerDeadLetters.Add(1);
    }

    private async Task PublishToDeadLetterAsync(
        IChannel channel,
        BasicDeliverEventArgs args,
        string reason,
        CancellationToken cancellationToken)
    {
        var headers = CopyHeaders(args);
        headers["x-error-reason"] = reason;
        headers["x-dead-lettered-at-utc"] = DateTime.UtcNow.ToString("O");

        var properties = new BasicProperties
        {
            Persistent = true,
            MessageId = args.BasicProperties.MessageId,
            Type = args.BasicProperties.Type,
            Timestamp = new AmqpTimestamp(DateTimeOffset.UtcNow.ToUnixTimeSeconds()),
            Headers = headers
        };

        await channel.BasicPublishAsync(
            exchange: _options.DeadLetterExchange,
            routingKey: _options.DeadLetterRoutingKey,
            mandatory: false,
            basicProperties: properties,
            body: args.Body,
            cancellationToken: cancellationToken);
    }

    private static BasicProperties CreateRetryProperties(BasicDeliverEventArgs args, int retryAttempt)
    {
        var headers = CopyHeaders(args);
        headers["x-retry-count"] = retryAttempt;

        return new BasicProperties
        {
            Persistent = true,
            MessageId = args.BasicProperties.MessageId,
            Type = args.BasicProperties.Type,
            Timestamp = new AmqpTimestamp(DateTimeOffset.UtcNow.ToUnixTimeSeconds()),
            Headers = headers
        };
    }

    private static Dictionary<string, object?> CopyHeaders(BasicDeliverEventArgs args)
    {
        return args.BasicProperties.Headers is null
            ? new Dictionary<string, object?>()
            : args.BasicProperties.Headers.ToDictionary(x => x.Key, x => x.Value);
    }

    private static int GetRetryAttempt(BasicDeliverEventArgs args)
    {
        if (args.BasicProperties.Headers is null ||
            !args.BasicProperties.Headers.TryGetValue("x-retry-count", out var raw) ||
            raw is null)
        {
            return 0;
        }

        return raw switch
        {
            int value => value,
            long value => (int)value,
            byte[] bytes when int.TryParse(Encoding.UTF8.GetString(bytes), out var value) => value,
            _ => 0
        };
    }

    private static string[] TryGetHeader(BasicDeliverEventArgs args, string key)
    {
        if (args.BasicProperties.Headers is null ||
            !args.BasicProperties.Headers.TryGetValue(key, out var raw) ||
            raw is null)
        {
            return [];
        }

        return raw switch
        {
            string value => [value],
            byte[] bytes => [Encoding.UTF8.GetString(bytes)],
            _ => [raw.ToString() ?? string.Empty]
        };
    }
}
