using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NotificationsService.Application.Ports;
using NotificationsService.Infrastructure.Observability;
using NotificationsService.Infrastructure.Persistence;
using Serilog.Context;

namespace NotificationsService.Infrastructure.Messaging;

public class OutboxPublisherService(
    IServiceScopeFactory scopeFactory,
    IOptions<RabbitMqOptions> options,
    ILogger<OutboxPublisherService> logger) : BackgroundService
{
    private readonly RabbitMqOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
                var publisher = scope.ServiceProvider.GetRequiredService<IEventPublisher>();

                var messages = await db.OutboxMessages
                    .Where(x => x.PublishedAtUtc == null)
                    .OrderBy(x => x.CreatedAtUtc)
                    .Take(_options.OutboxBatchSize)
                    .ToListAsync(stoppingToken);

                foreach (var message in messages)
                {
                    using var traceScope = LogContext.PushProperty("TraceId", message.TraceParent);
                    using var correlationScope = LogContext.PushProperty(
                        "CorrelationId",
                        TryReadCorrelationId(message.PayloadJson));

                    try
                    {
                        await publisher.PublishAsync(
                            message.EventId.ToString(),
                            message.EventType,
                            message.PayloadJson,
                            message.RoutingKey,
                            new Dictionary<string, string?>
                            {
                                ["traceparent"] = message.TraceParent,
                                ["tracestate"] = message.TraceState,
                                ["correlationId"] = TryReadCorrelationId(message.PayloadJson),
                                ["eventType"] = message.EventType
                            },
                            stoppingToken);

                        message.MarkPublished();
                        logger.LogInformation(
                            "Evento publicado desde outbox. EventId={EventId} EventType={EventType} RoutingKey={RoutingKey}",
                            message.EventId,
                            message.EventType,
                            message.RoutingKey);
                    }
                    catch (Exception ex)
                    {
                        FinBankObservability.BrokerPublishFailures.Add(
                            1,
                            [new KeyValuePair<string, object?>("event.type", message.EventType)]);
                        message.MarkPublishFailed(ex.Message);
                        logger.LogWarning(
                            ex,
                            "Fallo publicando evento desde outbox. EventId={EventId} EventType={EventType} Attempt={Attempt}",
                            message.EventId,
                            message.EventType,
                            message.PublishAttempts);
                    }
                }

                if (messages.Count > 0)
                    await db.SaveChangesAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Outbox publisher falló. Se reintentará en el siguiente ciclo.");
            }

            await Task.Delay(TimeSpan.FromSeconds(_options.OutboxPollingSeconds), stoppingToken);
        }
    }

    private static string? TryReadCorrelationId(string payloadJson)
    {
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(payloadJson);
            return document.RootElement.TryGetProperty("correlationId", out var value)
                ? value.GetString()
                : null;
        }
        catch
        {
            return null;
        }
    }
}
