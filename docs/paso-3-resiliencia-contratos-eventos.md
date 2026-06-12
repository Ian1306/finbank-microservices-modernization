# Paso 3 - Resiliencia y contratos de eventos

## Diagnostico tecnico

### Que estaba implementado

- `notifications-service` existe como microservicio extraido y persiste notificaciones en PostgreSQL propio.
- `audit-service` existe como segundo microservicio extraido y persiste auditoria en PostgreSQL propio.
- RabbitMQ esta definido en `docker-compose.yml` con Management UI en `http://localhost:15672`.
- `notifications-service` publicaba `NotificationCreatedEvent` en el exchange topic `finbank.events`.
- `audit-service` consumia desde `audit.notification-created` y creaba un registro de auditoria.
- Existia idempotencia parcial por `audit.audit_logs.processed_event_id` con indice unico.
- El monolito remanente llama a `notifications-service` por HTTP cuando `Notifications:Mode=Remote`.

### Que faltaba para cumplir el Paso 3

- Contratos compartidos, formales y versionados.
- Metadata estandar en eventos: `EventId`, `EventType`, `EventVersion`, `OccurredAtUtc`, `CorrelationId`, `Source`.
- Documentacion de productores, consumidores, schemas y versionamiento.
- Retry finito con backoff exponencial para consumers.
- Dead Letter Queue para mensajes invalidos o agotados.
- Tabla formal de mensajes procesados por consumidor.
- Logs explicitos de publicacion, consumo, duplicados, retry y DLQ.
- Outbox Pattern para reducir perdida de eventos si RabbitMQ falla despues de guardar la notificacion.
- Evidencia de happy path y failure path.

### Riesgos tecnicos detectados

- Antes del Paso 3, `BasicNack(requeue: true)` podia crear retry infinito ante mensajes venenosos.
- La publicacion directa despues de guardar la notificacion podia perder eventos si RabbitMQ fallaba.
- Los DTOs de eventos estaban duplicados por servicio, con riesgo de drift contractual.
- `EnsureCreated` no es ideal para evolucion de schema en ambientes vivos; se dejaron `create table if not exists` defensivos, pero para produccion conviene migraciones EF versionadas.
- El endpoint interno `/internal/notifications` sigue abierto dentro del entorno; en produccion debe protegerse con autenticacion servicio-a-servicio, mTLS o red privada estricta.
- El monolito remanente no tiene hoy eventos de broker que deba consumir. Se mantiene como productor indirecto del flujo al invocar `notifications-service`; si en pasos futuros requiere reaccionar a `AuditLogCreated`, ya existe el contrato.

## Archivos modificados o creados

### Creados

- `building-blocks/Contracts/FinBank.Contracts.csproj`
- `building-blocks/Contracts/Events/IntegrationEventV1.cs`
- `building-blocks/Contracts/Events/NotificationCreatedEventV1.cs`
- `building-blocks/Contracts/Events/AuditLogCreatedEventV1.cs`
- `notifications-service/Application/Ports/OutboxMessageData.cs`
- `notifications-service/Infrastructure/Persistence/OutboxMessage.cs`
- `notifications-service/Infrastructure/Messaging/OutboxPublisherService.cs`
- `audit-service/Infrastructure/Persistence/ProcessedMessage.cs`
- `docs/paso-3-resiliencia-contratos-eventos.md`

### Modificados

- `notifications-service/NotificationsService.csproj`
- `notifications-service/Application/Handlers/CreateNotificationCommandHandler.cs`
- `notifications-service/Application/Ports/IEventPublisher.cs`
- `notifications-service/Application/Ports/INotificationRepository.cs`
- `notifications-service/Infrastructure/Messaging/RabbitMqEventPublisher.cs`
- `notifications-service/Infrastructure/Persistence/NotificationsDbContext.cs`
- `notifications-service/Infrastructure/Repositories/EfNotificationRepository.cs`
- `notifications-service/Program.cs`
- `notifications-service/appsettings.json`
- `notifications-service/appsettings.Development.json`
- `audit-service/AuditService.csproj`
- `audit-service/Infrastructure/Messaging/RabbitMqNotificationCreatedConsumer.cs`
- `audit-service/Infrastructure/Persistence/AuditDbContext.cs`
- `audit-service/Program.cs`
- `audit-service/appsettings.json`
- `audit-service/appsettings.Development.json`
- `docker-compose.yml`

## Arquitectura de eventos

```mermaid
flowchart LR
    M[Monolito remanente] -->|HTTP interno| N[notifications-service]
    N --> NDB[(notifications DB)]
    N -->|OutboxMessage| NDB
    OP[OutboxPublisherService] --> NDB
    OP -->|NotificationCreatedEventV1| R[(RabbitMQ)]
    R -->|audit.notification-created| A[audit-service]
    A --> ADB[(audit DB)]
    ADB --> PM[processed_messages]
    R -->|fallos agotados| DLQ[audit.notification-created.dlq]
```

## Productores y consumidores

| Evento | Version | Productor | Exchange | Routing key | Consumidor | Queue |
| --- | --- | --- | --- | --- | --- | --- |
| `NotificationCreated` | `1.0` | `notifications-service` via Outbox | `finbank.events` | `notifications.created` | `audit-service` | `audit.notification-created` |
| `AuditLogCreated` | `1.0` | Reservado para `audit-service` | Pendiente | Pendiente | Pendiente | Pendiente |

## Contratos de eventos

Todos los eventos V1 comparten metadata:

```json
{
  "eventId": "uuid",
  "eventType": "string",
  "eventVersion": "1.0",
  "occurredAtUtc": "2026-06-12T12:00:00Z",
  "correlationId": "string",
  "source": "service-name",
  "payload": {}
}
```

### NotificationCreatedEventV1

```json
{
  "eventId": "4c64d9d4-5b63-47a5-b061-70e6fc66f1bd",
  "eventType": "NotificationCreated",
  "eventVersion": "1.0",
  "occurredAtUtc": "2026-06-12T12:00:00Z",
  "correlationId": "trace-or-correlation-id",
  "source": "notifications-service",
  "payload": {
    "notificationId": "uuid",
    "userId": "uuid",
    "title": "Notification created",
    "message": "Audit async flow test",
    "type": "AccountCreated"
  }
}
```

### AuditLogCreatedEventV1

Contrato creado para el siguiente flujo de auditoria. No se publica todavia para no inventar un consumidor que el flujo actual no necesita.

```json
{
  "eventId": "uuid",
  "eventType": "AuditLogCreated",
  "eventVersion": "1.0",
  "occurredAtUtc": "2026-06-12T12:00:00Z",
  "correlationId": "trace-or-correlation-id",
  "source": "audit-service",
  "payload": {
    "auditLogId": "uuid",
    "userId": "uuid",
    "action": "NOTIFICATION_CREATED",
    "metadataJson": "{}",
    "processedEventId": "uuid"
  }
}
```

## Versionamiento

- El nombre logico queda en `eventType`.
- La version compatible queda en `eventVersion`.
- Cambios compatibles agregan campos opcionales manteniendo `1.0`.
- Cambios incompatibles crean una clase nueva, por ejemplo `NotificationCreatedEventV2`, nuevo schema documentado y convivencia temporal entre consumidores.

## Patrones implementados

### 1. Retry + backoff exponencial

`audit-service` reintenta mensajes fallidos hasta `RabbitMq:MaxRetryAttempts`.

- Intento 1: `RetryBaseDelayMilliseconds * 2^0`
- Intento 2: `RetryBaseDelayMilliseconds * 2^1`
- Intento 3: `RetryBaseDelayMilliseconds * 2^2`

El contador viaja en header `x-retry-count` y se loguea con `Retry ejecutado para evento`.

### 2. Dead Letter Queue

Se declara:

- DLX: `finbank.events.dlx`
- DLQ: `audit.notification-created.dlq`
- Routing key: `notifications.created.dead`

Mensajes con JSON invalido, contrato invalido o retries agotados se publican a DLQ con headers:

- `x-error-reason`
- `x-dead-lettered-at-utc`

### 3. Idempotency Key

`audit-service` usa `EventId` como idempotency key por consumidor:

- Tabla: `audit.processed_messages`
- Indice unico: `(event_id, consumer)`
- Consumer: `audit-service.notification-created`

Si el evento ya fue procesado, se loguea `Evento duplicado ignorado por idempotencia` y se confirma con ACK.

### 4. Outbox Pattern

`notifications-service` guarda en la misma transaccion:

- La fila en `notifications.notifications`.
- La fila en `notifications.outbox_messages`.

`OutboxPublisherService` publica pendientes a RabbitMQ y marca `published_at_utc`. Si falla, incrementa `publish_attempts` y deja `last_error`.

## Happy path

```mermaid
sequenceDiagram
    participant M as Monolito
    participant N as notifications-service
    participant DBN as notifications DB
    participant O as OutboxPublisher
    participant R as RabbitMQ
    participant A as audit-service
    participant DBA as audit DB

    M->>N: POST /internal/notifications
    N->>DBN: Insert notification + outbox message
    N-->>M: 201 Created
    O->>DBN: Leer outbox pendiente
    O->>R: Publish NotificationCreatedEventV1
    O->>DBN: Marcar published_at_utc
    R-->>A: Deliver audit.notification-created
    A->>DBA: Verificar processed_messages
    A->>DBA: Insert audit_log + processed_message
    A-->>R: ACK
```

## Failure path con retry y DLQ

```mermaid
sequenceDiagram
    participant R as RabbitMQ
    participant A as audit-service
    participant DLQ as audit.notification-created.dlq

    R-->>A: Deliver NotificationCreatedEventV1
    A->>A: Falla procesamiento
    A->>A: Espera backoff exponencial
    A->>R: Republica con x-retry-count=1 y ACK original
    R-->>A: Redeliver
    A->>A: Falla procesamiento
    A->>A: Espera backoff exponencial
    A->>R: Republica con x-retry-count=2 y ACK original
    R-->>A: Redeliver
    A->>A: Falla luego de max retries
    A->>DLQ: Publica mensaje con x-error-reason
    A-->>R: ACK original
```

## Como probar

### Levantar infraestructura

```powershell
docker compose up --build
```

Si tienes volumenes previos y quieres validar desde cero:

```powershell
docker compose down -v
docker compose up --build
```

### Builds .NET

```powershell
dotnet build .\notifications-service\NotificationsService.csproj
dotnet build .\audit-service\AuditService.csproj
dotnet build .\src\ModularBank\ModularBank.csproj
dotnet test .\tests\ModularBank.Tests\ModularBank.Tests.csproj
```

### Validar RabbitMQ

Abrir:

```text
http://localhost:15672
```

Credenciales:

```text
bank / bank
```

Validar:

- Exchange `finbank.events`.
- Exchange `finbank.events.dlx`.
- Queue `audit.notification-created`.
- Queue `audit.notification-created.dlq`.

### Probar happy path

Crear una notificacion interna:

```powershell
$userId = [guid]::NewGuid()
$correlationId = [guid]::NewGuid().ToString()

Invoke-RestMethod -Method Post `
  -Uri http://localhost:5236/internal/notifications `
  -ContentType 'application/json' `
  -Body (@{
    userId = $userId
    type = "AccountCreated"
    payload = @{
      message = "Paso 3 happy path"
      correlationId = $correlationId
    }
  } | ConvertTo-Json -Depth 5)
```

Consultar evidencia en PostgreSQL:

```powershell
docker compose exec notifications-postgres psql -U bank -d notifications_service `
  -c "select event_type, routing_key, published_at_utc, publish_attempts from notifications.outbox_messages order by created_at_utc desc limit 5;"

docker compose exec audit-postgres psql -U bank -d audit_service `
  -c "select action, processed_event_id, created_at from audit.audit_logs order by created_at desc limit 5;"

docker compose exec audit-postgres psql -U bank -d audit_service `
  -c "select event_id, event_type, consumer, processed_at_utc from audit.processed_messages order by processed_at_utc desc limit 5;"
```

### Probar idempotencia

En RabbitMQ UI, publicar dos veces el mismo JSON en:

- Exchange: `finbank.events`
- Routing key: `notifications.created`

Usar el mismo `eventId` en ambos mensajes. Luego validar:

```powershell
docker compose logs audit-service | Select-String "Evento duplicado ignorado"

docker compose exec audit-postgres psql -U bank -d audit_service `
  -c "select processed_event_id, count(*) from audit.audit_logs group by processed_event_id having count(*) > 1;"
```

La consulta no debe devolver filas.

### Probar failure path y DLQ

Publicar un contrato invalido desde RabbitMQ UI:

- Exchange: `finbank.events`
- Routing key: `notifications.created`

Payload:

```json
{
  "eventId": "00000000-0000-0000-0000-000000000000",
  "eventType": "NotificationCreated",
  "eventVersion": "1.0",
  "occurredAtUtc": "2026-06-12T12:00:00Z",
  "correlationId": "failure-path",
  "source": "manual-test",
  "payload": {}
}
```

Validar en RabbitMQ UI que `audit.notification-created.dlq` tenga el mensaje. Tambien puedes revisar logs:

```powershell
docker compose logs audit-service | Select-String "DLQ|Retry ejecutado|Evento fallido"
```

Para forzar retries, detener temporalmente `audit-postgres` despues de que el consumer este activo y publicar un evento valido:

```powershell
docker compose stop audit-postgres
```

Luego revisar:

```powershell
docker compose logs audit-service | Select-String "Retry ejecutado"
docker compose start audit-postgres
```

## Evidencias recomendadas para la entrega

- Screenshot de RabbitMQ con `finbank.events`, `finbank.events.dlx`, `audit.notification-created` y `audit.notification-created.dlq`.
- Logs de `notifications-service` mostrando `Evento publicado desde outbox`.
- Logs de `audit-service` mostrando `Evento consumido correctamente`.
- Logs de duplicado mostrando `Evento duplicado ignorado por idempotencia`.
- Logs de retry mostrando `Retry ejecutado para evento`.
- Screenshot o query de DLQ con mensaje fallido.
- Query de `notifications.outbox_messages` con `published_at_utc` lleno.
- Query de `audit.processed_messages` con `event_id` y `consumer`.

## Recomendaciones pendientes

- Migrar `EnsureCreated` y SQL defensivo a migraciones EF Core versionadas.
- Proteger `/internal/notifications` con autenticacion servicio-a-servicio.
- Agregar observabilidad distribuida con OpenTelemetry y propagacion de `CorrelationId`.
- Publicar `AuditLogCreatedEventV1` cuando exista un consumidor real.
- Considerar retry diferido con exchange/queue TTL si se quiere evitar que el consumer espere durante backoff.
