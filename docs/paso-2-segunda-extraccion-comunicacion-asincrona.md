# Paso 2 - Segunda extraccion y comunicacion asincrona

## Modulo seleccionado

El segundo modulo seleccionado es `audit`.

## Justificacion

Audit es buen candidato porque registra operaciones para trazabilidad regulatoria, tiene una relacion clara con eventos generados por otros modulos y puede consumir eventos de negocio sin afectar directamente la consistencia fuerte de cuentas o transferencias. Ademas, permite demostrar comunicacion asincrona con bajo riesgo frente a modulos criticos como accounts o transfers.

## Arquitectura usada

Se creo `audit-service` como segundo microservicio independiente con:

- Clean Architecture
- Arquitectura Hexagonal
- CQRS
- Database-per-Service
- Comunicacion asincrona via RabbitMQ

El modulo Audit original del monolito se mantiene para preservar rollback y compatibilidad durante la migracion.

## Relacion con notifications-service

`notifications-service` publica un evento `NotificationCreatedEvent` despues de persistir una notificacion. `audit-service` consume ese evento desde RabbitMQ y crea un registro de auditoria en su base exclusiva.

## Broker elegido

Se usa RabbitMQ porque permite mensajeria durable, exchange/queue/routing key, ACK/NACK explicitos y desacoplamiento entre servicios.

Configuracion:

- Exchange: `finbank.events`
- Routing key: `notifications.created`
- Queue: `audit.notification-created`
- UI: `http://localhost:15672`
- Usuario: `bank`
- Password: `bank`

## Contrato del evento

```json
{
  "eventId": "uuid",
  "eventType": "NotificationCreated",
  "version": "1.0",
  "occurredAt": "datetime",
  "traceId": "string",
  "data": {
    "notificationId": "uuid",
    "userId": "uuid",
    "title": "string",
    "message": "string",
    "type": "string"
  }
}
```

## Consistencia eventual

La creacion de una notificacion y el registro de auditoria no estan en la misma transaccion distribuida. Primero se guarda la notificacion, luego se publica el evento. `audit-service` consume el evento y registra la auditoria de forma asincrona.

Esto implica consistencia eventual: puede existir un pequeno intervalo donde la notificacion ya existe, pero su auditoria aun no fue registrada.

## Idempotencia

`audit-service` persiste `ProcessedEventId` en la tabla `audit.audit_logs` y configura un indice unico sobre `processed_event_id`.

Si RabbitMQ entrega el mismo mensaje mas de una vez:

1. El handler consulta si el `ProcessedEventId` ya existe.
2. Si existe, no inserta otra auditoria.
3. El consumidor confirma el mensaje con ACK.

## Flujo paso a paso

1. El monolito remanente llama a `notifications-service` usando `HttpNotificationsService`.
2. `notifications-service` guarda la notificacion en su base PostgreSQL.
3. `notifications-service` publica `NotificationCreatedEvent` en RabbitMQ.
4. RabbitMQ enruta el mensaje al queue `audit.notification-created`.
5. `audit-service` consume el mensaje.
6. `audit-service` ejecuta `CreateAuditLogCommandHandler`.
7. El handler valida idempotencia por `ProcessedEventId`.
8. `audit-service` guarda el registro de auditoria.
9. El consumidor confirma el mensaje con ACK.

## Archivos creados

- `audit-service/Domain/AuditLog.cs`
- `audit-service/Domain/AuditActionType.cs`
- `audit-service/Application/Commands/CreateAuditLogCommand.cs`
- `audit-service/Application/Queries/GetAuditLogsQuery.cs`
- `audit-service/Application/Handlers/CreateAuditLogCommandHandler.cs`
- `audit-service/Application/Handlers/GetAuditLogsQueryHandler.cs`
- `audit-service/Application/DTOs/AuditLogDto.cs`
- `audit-service/Application/DTOs/NotificationCreatedEvent.cs`
- `audit-service/Application/Ports/IAuditLogRepository.cs`
- `audit-service/Infrastructure/Persistence/AuditDbContext.cs`
- `audit-service/Infrastructure/Repositories/EfAuditLogRepository.cs`
- `audit-service/Infrastructure/Messaging/RabbitMqNotificationCreatedConsumer.cs`
- `audit-service/Api/AuditEndpoints.cs`
- `audit-service/Program.cs`
- `audit-service/appsettings.json`
- `audit-service/appsettings.Development.json`
- `audit-service/AuditService.csproj`
- `audit-service/Dockerfile`
- `notifications-service/Application/DTOs/NotificationCreatedEvent.cs`
- `notifications-service/Application/Ports/IEventPublisher.cs`
- `notifications-service/Infrastructure/Messaging/RabbitMqEventPublisher.cs`

## Archivos modificados

- `docker-compose.yml`
- `gateway/nginx.conf`
- `notifications-service/NotificationsService.csproj`
- `notifications-service/Program.cs`
- `notifications-service/Application/Handlers/CreateNotificationCommandHandler.cs`
- `notifications-service/appsettings.json`
- `notifications-service/appsettings.Development.json`

## Diagramas

### Arquitectura final

```mermaid
graph TD
    Client([Cliente HTTP])
    Gateway[Nginx Gateway]
    Monolith[Monolito remanente]
    Notifications[notifications-service]
    Audit[audit-service]
    Rabbit[(RabbitMQ)]
    MonolithDb[(PostgreSQL modular_bank)]
    NotificationsDb[(PostgreSQL notifications_service)]
    AuditDb[(PostgreSQL audit_service)]

    Client --> Gateway
    Gateway -->|/notifications, /api/notifications| Notifications
    Gateway -->|/audit, /api/audit| Audit
    Gateway -->|resto| Monolith

    Monolith --> MonolithDb
    Monolith -->|POST /internal/notifications| Notifications
    Notifications --> NotificationsDb
    Notifications -->|NotificationCreatedEvent| Rabbit
    Rabbit -->|audit.notification-created| Audit
    Audit --> AuditDb
```

### Secuencia asincrona

```mermaid
sequenceDiagram
    participant M as Monolito
    participant N as notifications-service
    participant R as RabbitMQ
    participant A as audit-service
    participant DB as audit-db

    M->>N: POST /internal/notifications
    N->>N: Guardar notificacion
    N->>R: Publish NotificationCreatedEvent
    R-->>A: Deliver event
    A->>DB: Buscar ProcessedEventId
    alt Evento nuevo
        A->>DB: Insert audit_log
    else Evento duplicado
        A->>A: No insertar
    end
    A-->>R: ACK
```

## Como levantar el proyecto

```powershell
docker compose up --build
```

Servicios:

- Gateway: `http://localhost:8080`
- RabbitMQ UI: `http://localhost:15672`
- RabbitMQ AMQP: `localhost:5672`
- Notifications service dev port: `http://localhost:5236`
- Audit service dev port: `http://localhost:5237`
- Monolito DB: `localhost:5433`
- Notifications DB: `localhost:5434`
- Audit DB: `localhost:5435`

## Como probar RabbitMQ

```powershell
docker compose ps rabbitmq
```

Abrir:

```text
http://localhost:15672
```

Credenciales:

```text
bank / bank
```

Validar que exista:

- Exchange: `finbank.events`
- Queue: `audit.notification-created`
- Binding: `notifications.created`

## Como probar el flujo completo

1. Levantar servicios:

```powershell
docker compose up --build
```

2. Registrar usuario:

```powershell
$auth = Invoke-RestMethod -Method Post `
  -Uri http://localhost:8080/auth/register `
  -ContentType 'application/json' `
  -Body (@{
    email = "audit-flow@example.com"
    password = "Password123!"
    name = "Audit Flow"
  } | ConvertTo-Json)
```

3. Crear cuenta:

```powershell
$headers = @{ Authorization = "Bearer $($auth.accessToken)" }
$account = Invoke-RestMethod -Method Post `
  -Uri http://localhost:8080/accounts `
  -Headers $headers `
  -ContentType 'application/json' `
  -Body '{}'
```

4. Crear notificacion interna para generar evento:

```powershell
Invoke-RestMethod -Method Post `
  -Uri http://localhost:5236/internal/notifications `
  -ContentType 'application/json' `
  -Body (@{
    userId = "REEMPLAZAR-POR-USER-ID-DEL-JWT-O-USUARIO"
    type = "AccountCreated"
    payload = @{
      message = "Audit async flow test"
      traceId = [guid]::NewGuid().ToString()
    }
  } | ConvertTo-Json -Depth 4)
```

Nota: `/internal/notifications` no se enruta por el gateway. En desarrollo se publica `notifications-service` en `localhost:5236` para probar el flujo asincrono.

5. Consultar auditoria:

```powershell
Invoke-RestMethod `
  -Uri http://localhost:8080/audit `
  -Headers $headers
```

## Como probar idempotencia

Publicar dos veces el mismo mensaje con el mismo `eventId` en RabbitMQ hacia:

- Exchange: `finbank.events`
- Routing key: `notifications.created`

Luego consultar:

```sql
select processed_event_id, count(*)
from audit.audit_logs
group by processed_event_id
having count(*) > 1;
```

Debe devolver cero filas.

## Riesgos pendientes

- La publicacion del evento ocurre despues de guardar la notificacion, pero aun no usa Outbox Pattern.
- Si RabbitMQ falla despues de guardar la notificacion, puede perderse la auditoria hasta implementar outbox/retry.
- El endpoint interno de notifications debe protegerse con token interno, mTLS o red privada estricta en produccion.

## Puntos de mejora detectados

### Mejoras obligatorias para cumplir el Paso 2

- Mantener RabbitMQ, audit-service y audit-db en `docker-compose.yml`.
- Mantener `GET /audit` protegido por JWT.
- Mantener idempotencia por `processed_event_id`.
- Confirmar mensajes con ACK solo despues de procesar.

### Mejoras recomendadas para produccion

- Implementar Outbox Pattern en `notifications-service`.
- Agregar DLQ para mensajes no procesables.
- Agregar retry con backoff.
- Proteger endpoints internos con autenticacion de servicio a servicio.
- Crear migraciones EF Core versionadas en lugar de `EnsureCreated`.

### Mejoras opcionales para pasos futuros

- Trazabilidad distribuida con OpenTelemetry.
- Observabilidad con metricas de RabbitMQ y consumidores.
- Correlation IDs de extremo a extremo.
- Dashboard de eventos procesados.
