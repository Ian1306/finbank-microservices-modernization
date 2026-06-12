# Paso 4 - Observabilidad y trazabilidad distribuida

## Diagnostico tecnico

### Estado previo

- `ModularBank`, `notifications-service` y `audit-service` usaban logging estándar de ASP.NET Core en consola.
- Existian health checks simples:
  - `ModularBank`: `/health` devolvia `ok`.
  - `notifications-service`: `/health` devolvia `ok`.
  - `audit-service`: `/health` usaba `MapHealthChecks`.
- RabbitMQ tenia Management UI en `http://localhost:15672`.
- El Paso 3 ya tenia logs funcionales para eventos publicados, consumidos, duplicados, retries y DLQ.
- No habia OpenTelemetry, Jaeger, Prometheus, Grafana, logs JSON, `/metrics`, ni propagacion formal de `traceparent` por broker.

### Faltaba para cumplir Paso 4

- Logs estructurados JSON con `TraceId`, `SpanId`, `CorrelationId`, `ServiceName` y `Environment`.
- Trazas distribuidas para:
  - requests inbound ASP.NET Core;
  - llamadas outbound `HttpClient`;
  - EF Core;
  - publish y consume RabbitMQ.
- Propagar `traceparent` y `tracestate` por HTTP y por headers AMQP.
- Endpoint `/metrics` por servicio.
- Health checks con base de datos y broker.
- Stack de observabilidad en Docker Compose.
- Configuracion de Prometheus y dashboard inicial Grafana.
- Logs JSON del gateway y metricas de Nginx.

### Riesgos de instrumentacion

- Gateway Nginx no crea spans por si mismo. Puede reenviar `traceparent` si el cliente lo envia y generar `X-Correlation-Id` con `$request_id`; el primer span real se crea en ASP.NET Core.
- El Outbox Pattern desacopla el request HTTP del publish. Para no perder trazabilidad se persiste `traceparent` y `tracestate` en `notifications.outbox_messages`.
- La instrumentacion EF Core y el exporter Prometheus de OpenTelemetry estan en paquetes prerelease oficiales.
- Agregar SQL statements completos en trazas puede filtrar datos sensibles; se dejo EF instrumentation sin statement text.
- El exporter Prometheus de RabbitMQ requiere habilitar `rabbitmq_prometheus`.

## Stack elegido

- Serilog: logs JSON a stdout.
- OpenTelemetry: trazas y metricas.
- Jaeger: visualizacion de trazas con OTLP habilitado.
- Prometheus: scraping de `/metrics`, Nginx exporter y RabbitMQ.
- Grafana: dashboard provisionado.
- RabbitMQ Management UI: broker y colas.

## Componentes instrumentados

| Componente | Logs JSON | Traces | Metricas | Health |
| --- | --- | --- | --- | --- |
| Gateway Nginx | Si | Reenvia headers | `gateway-metrics:9113` | `nginx_status` interno |
| ModularBank | Si | ASP.NET, HttpClient, EF Core | `/metrics` | DB contexts |
| notifications-service | Si | ASP.NET, EF Core, RabbitMQ producer | `/metrics` | DB + RabbitMQ |
| audit-service | Si | ASP.NET, EF Core, RabbitMQ consumer | `/metrics` | DB + RabbitMQ |
| RabbitMQ | Logs del contenedor | Headers AMQP | `:15692/metrics` | healthcheck Docker |

## Propagacion de TraceId

### HTTP

- ASP.NET Core lee y continua `traceparent` automaticamente via W3C TraceContext.
- `HttpClient` propaga `traceparent` y `tracestate` automaticamente con OpenTelemetry.
- `ModularBank` agrega `X-Correlation-Id` en llamadas hacia `notifications-service`.
- Gateway Nginx reenvia:
  - `traceparent`
  - `tracestate`
  - `X-Correlation-Id`

### Broker

`notifications-service` guarda en outbox:

- `traceparent`
- `tracestate`
- `correlationId`

`OutboxPublisherService` crea un span producer `rabbitmq publish NotificationCreated` y publica headers AMQP:

- `traceparent`
- `tracestate`
- `correlationId`
- `eventType`

`audit-service` extrae esos headers, crea un span consumer `rabbitmq consume NotificationCreated` y registra logs con el mismo contexto.

## Metricas clave

OpenTelemetry expone metricas HTTP y runtime. Tambien se agregaron metricas custom:

- `finbank_broker_messages_published_total`
- `finbank_broker_publish_failures_total`
- `finbank_broker_messages_processed_total`
- `finbank_broker_messages_duplicated_total`
- `finbank_broker_consumer_retries_total`
- `finbank_broker_messages_dlq_total`

Prometheus tambien scrapea:

- Nginx exporter.
- RabbitMQ Prometheus plugin.

## Diagrama end-to-end

```mermaid
sequenceDiagram
    participant C as Cliente
    participant G as Gateway Nginx
    participant M as ModularBank
    participant N as notifications-service
    participant O as Outbox
    participant R as RabbitMQ
    participant A as audit-service
    participant J as Jaeger
    participant P as Prometheus

    C->>G: HTTP traceparent opcional
    G->>M: HTTP + traceparent/tracestate + X-Correlation-Id
    M->>N: HttpClient + W3C TraceContext
    N->>O: Guarda evento + traceparent/tracestate
    O->>R: Publish AMQP + traceparent/tracestate
    R-->>A: Deliver AMQP
    A->>A: Consume continuando trace
    M-->>J: Spans OTLP
    N-->>J: Spans OTLP
    A-->>J: Spans OTLP
    P->>M: Scrape /metrics
    P->>N: Scrape /metrics
    P->>A: Scrape /metrics
    P->>G: Scrape gateway exporter
    P->>R: Scrape rabbitmq metrics
```

## Archivos creados

- `src/ModularBank/Shared/Infrastructure/Observability/FinBankObservability.cs`
- `notifications-service/Infrastructure/Observability/FinBankObservability.cs`
- `audit-service/Infrastructure/Observability/FinBankObservability.cs`
- `observability/prometheus/prometheus.yml`
- `observability/grafana/provisioning/datasources/prometheus.yml`
- `observability/grafana/provisioning/dashboards/dashboards.yml`
- `observability/grafana/dashboards/finbank-observability.json`
- `docs/paso-4-observabilidad-trazabilidad.md`

## Archivos modificados

- `docker-compose.yml`
- `gateway/nginx.conf`
- `src/ModularBank/Program.cs`
- `src/ModularBank/ModularBank.csproj`
- `src/ModularBank/appsettings.json`
- `src/ModularBank/appsettings.Development.json`
- `src/ModularBank/Modules/Notifications/Infrastructure/NotificationsModuleExtensions.cs`
- `notifications-service/Program.cs`
- `notifications-service/NotificationsService.csproj`
- `notifications-service/appsettings.json`
- `notifications-service/appsettings.Development.json`
- `notifications-service/Application/Handlers/CreateNotificationCommandHandler.cs`
- `notifications-service/Application/Ports/IEventPublisher.cs`
- `notifications-service/Application/Ports/OutboxMessageData.cs`
- `notifications-service/Infrastructure/Messaging/RabbitMqEventPublisher.cs`
- `notifications-service/Infrastructure/Messaging/OutboxPublisherService.cs`
- `notifications-service/Infrastructure/Persistence/NotificationsDbContext.cs`
- `notifications-service/Infrastructure/Persistence/OutboxMessage.cs`
- `notifications-service/Infrastructure/Repositories/EfNotificationRepository.cs`
- `audit-service/Program.cs`
- `audit-service/AuditService.csproj`
- `audit-service/appsettings.json`
- `audit-service/appsettings.Development.json`
- `audit-service/Infrastructure/Messaging/RabbitMqNotificationCreatedConsumer.cs`

## Paquetes agregados

En los tres servicios .NET:

- `Serilog.AspNetCore`
- `Serilog.Formatting.Compact`
- `Serilog.Enrichers.Environment`
- `OpenTelemetry.Extensions.Hosting`
- `OpenTelemetry.Instrumentation.AspNetCore`
- `OpenTelemetry.Instrumentation.Http`
- `OpenTelemetry.Instrumentation.EntityFrameworkCore`
- `OpenTelemetry.Instrumentation.Runtime`
- `OpenTelemetry.Exporter.OpenTelemetryProtocol`
- `OpenTelemetry.Exporter.Prometheus.AspNetCore`
- `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore`

## Servicios agregados en Docker Compose

- `jaeger`
- `prometheus`
- `grafana`
- `gateway-metrics`

RabbitMQ ahora habilita `rabbitmq_prometheus` y expone `15692`.

## URLs

- Gateway: `http://localhost:8080`
- ModularBank directo: `http://localhost:5235`
- Notifications: `http://localhost:5236`
- Audit: `http://localhost:5237`
- Jaeger: `http://localhost:16686`
- Prometheus: `http://localhost:9090`
- Grafana: `http://localhost:3000`
- RabbitMQ Management: `http://localhost:15672`
- RabbitMQ Prometheus: `http://localhost:15692/metrics`
- Gateway metrics exporter: `http://localhost:9113/metrics`

Credenciales:

- RabbitMQ: `bank / bank`
- Grafana: `bank / bank`

## Comandos

Levantar todo:

```powershell
docker compose up --build -d
```

Ver estado:

```powershell
docker compose ps
```

Health checks:

```powershell
Invoke-WebRequest -UseBasicParsing http://localhost:8080/health
Invoke-WebRequest -UseBasicParsing http://localhost:5236/health
Invoke-WebRequest -UseBasicParsing http://localhost:5237/health
```

Metricas:

```powershell
Invoke-WebRequest -UseBasicParsing http://localhost:5235/metrics
Invoke-WebRequest -UseBasicParsing http://localhost:5236/metrics
Invoke-WebRequest -UseBasicParsing http://localhost:5237/metrics
Invoke-WebRequest -UseBasicParsing http://localhost:9113/metrics
Invoke-WebRequest -UseBasicParsing http://localhost:15692/metrics
```

Logs correlacionados:

```powershell
docker compose logs modular-bank
docker compose logs notifications-service
docker compose logs audit-service
docker compose logs gateway
```

## Prueba end-to-end sugerida

Enviar una notificacion interna con `traceparent` propio para que tambien aparezca en gateway si se prueba por HTTP externo:

```powershell
$traceId = -join ((1..32) | ForEach-Object { '{0:x}' -f (Get-Random -Maximum 16) })
$spanId = -join ((1..16) | ForEach-Object { '{0:x}' -f (Get-Random -Maximum 16) })
$traceparent = "00-$traceId-$spanId-01"
$correlationId = [guid]::NewGuid().ToString()

Invoke-RestMethod -Method Post `
  -Uri http://localhost:5236/internal/notifications `
  -Headers @{
    traceparent = $traceparent
    "X-Correlation-Id" = $correlationId
  } `
  -ContentType 'application/json' `
  -Body (@{
    userId = [guid]::NewGuid()
    type = "AccountCreated"
    payload = @{
      message = "Paso 4 observability test"
      correlationId = $correlationId
    }
  } | ConvertTo-Json -Depth 5)
```

Luego validar:

- Jaeger: buscar servicios `notifications-service` y `audit-service`.
- Logs: buscar el `correlationId`.
- Prometheus: consultar `finbank_broker_messages_published_total`.
- Grafana: abrir dashboard `FinBank Observability`.

## Evidencias para entrega

- Screenshot de Jaeger con una traza que incluya HTTP, RabbitMQ producer y RabbitMQ consumer.
- Screenshot de Prometheus targets en estado `UP`.
- Screenshot de Grafana `FinBank Observability`.
- Logs JSON de `notifications-service` y `audit-service` con mismo `TraceId` o `CorrelationId`.
- Screenshot de RabbitMQ Management con queues y DLQ.
- Consulta Prometheus de:
  - `finbank_broker_messages_published_total`
  - `finbank_broker_messages_processed_total`
  - `finbank_broker_messages_dlq_total`

## Recomendaciones pendientes

- Usar un OpenTelemetry Collector dedicado entre servicios y backends.
- En produccion, proteger `/metrics` y limitar cardinalidad de tags.
- Evaluar Grafana Loki para centralizar logs JSON.
- Agregar dashboards separados por dominio: HTTP, broker, base de datos y resiliencia.
- Si el gateway debe crear spans propios, reemplazar Nginx simple por Envoy/OpenTelemetry Collector o Nginx con modulo compatible.
