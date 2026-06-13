# Arquitectura FinBank - Borrador tecnico

## 1. Introduccion

FinBank es un sistema bancario construido inicialmente como monolito modular en .NET 10 / ASP.NET Core. El repositorio `modular-bank-dotnet` evoluciono hacia una arquitectura hibrida aplicando Strangler Fig, microservicios, mensajeria asincrona, resiliencia y observabilidad distribuida.

Este documento resume el estado real del proyecto y sirve como base tecnica para redactar el documento final de arquitectura.

## 2. Objetivo del reto

El objetivo del Reto Practico #4 es transformar progresivamente un monolito modular hacia una arquitectura distribuida, documentando decisiones y evidencias tecnicas. La transformacion se realizo por pasos:

1. Extraer `notifications-service`.
2. Extraer `audit-service` y agregar comunicacion asincrona.
3. Formalizar contratos de eventos y resiliencia.
4. Agregar observabilidad y trazabilidad distribuida.
5. Documentar ADR y arquitectura final.

## 3. Estado inicial del monolito modular

El monolito esta en `src/ModularBank` y conserva estos modulos:

- Auth.
- Accounts.
- Transfers.
- Notifications.
- Audit.

La base `modular_bank` usa schemas por modulo:

- `auth`.
- `accounts`.
- `transfers`.
- `notifications`.
- `audit`.

El README documenta una arquitectura modular con dependencias entre modulos mediante interfaces publicas, por ejemplo `IAccountsService`, `INotificationsService` e `IAuditService`.

## 4. Arquitectura objetivo actual

La arquitectura actual es hibrida:

- Gateway Nginx como punto de entrada.
- Monolito remanente para Auth, Accounts, Transfers y fallback local.
- `notifications-service` como primer microservicio extraido.
- `audit-service` como segundo microservicio extraido.
- RabbitMQ para eventos.
- PostgreSQL por servicio.
- Stack de observabilidad con Jaeger, Prometheus y Grafana.

Servicios Docker principales:

- `modular-bank`: `http://localhost:5235`.
- `notifications-service`: `http://localhost:5236`.
- `audit-service`: `http://localhost:5237`.
- `gateway`: `http://localhost:8080`.
- `rabbitmq`: Management UI `http://localhost:15672`.
- `jaeger`: `http://localhost:16686`.
- `prometheus`: `http://localhost:9090`.
- `grafana`: `http://localhost:3000`.

## 5. Paso 1 - Primera extraccion

El primer modulo extraido fue `notifications`.

La decision se baso en su bajo riesgo transaccional frente a `accounts` y `transfers`. Las notificaciones pueden operar con consistencia eventual y permiten rollback mediante el modulo local que aun existe dentro del monolito.

Implementacion real:

- Nuevo servicio: `notifications-service`.
- Base exclusiva: `notifications_service`.
- Schema: `notifications`.
- Gateway enruta `/notifications` y `/api/notifications` al servicio.
- Monolito usa `Notifications:Mode` para elegir entre modo `Local` y `Remote`.
- En Docker Compose se usa `Notifications__Mode=Remote`.

Endpoints:

- `GET /notifications`: lectura protegida por JWT.
- `POST /internal/notifications`: escritura interna usada por el monolito.

## 6. Paso 2 - Segunda extraccion y comunicacion asincrona

El segundo modulo extraido fue `audit`.

La decision se baso en su naturaleza de trazabilidad y registro regulatorio, ideal para consumir eventos de negocio sin bloquear la operacion principal.

Implementacion real:

- Nuevo servicio: `audit-service`.
- Base exclusiva: `audit_service`.
- Schema: `audit`.
- Endpoint `GET /audit` protegido por JWT.
- RabbitMQ como broker.
- `notifications-service` publica eventos.
- `audit-service` consume eventos.

Flujo asincrono:

1. El monolito llama a `notifications-service`.
2. `notifications-service` crea una notificacion.
3. Se genera `NotificationCreated`.
4. RabbitMQ entrega el evento a `audit-service`.
5. `audit-service` crea un registro de auditoria `NOTIFICATION_CREATED`.

## 7. Paso 3 - Resiliencia y contratos de eventos

Se agrego un proyecto compartido de contratos:

- `building-blocks/Contracts/Events/IntegrationEventV1.cs`.
- `building-blocks/Contracts/Events/NotificationCreatedEventV1.cs`.
- `building-blocks/Contracts/Events/AuditLogCreatedEventV1.cs`.

Contrato activo:

- `NotificationCreatedEventV1`.
- `eventType`: `NotificationCreated`.
- `eventVersion`: `1.0`.
- Productor: `notifications-service`.
- Consumidor: `audit-service`.

Patrones implementados:

- Outbox Pattern en `notifications-service`.
- Tabla `notifications.outbox_messages`.
- Publisher background `OutboxPublisherService`.
- ACK manual en consumer.
- Retry finito con backoff exponencial.
- DLQ `audit.notification-created.dlq`.
- Idempotencia por tabla `audit.processed_messages`.
- Indice unico por `(event_id, consumer)`.

## 8. Paso 4 - Observabilidad y trazabilidad distribuida

Se agrego observabilidad en los tres servicios .NET:

- `modular-bank`.
- `notifications-service`.
- `audit-service`.

Stack:

- Serilog JSON.
- OpenTelemetry.
- Jaeger.
- Prometheus.
- Grafana.
- RabbitMQ Prometheus plugin.
- Nginx Prometheus exporter.

Propagacion:

- HTTP: `traceparent`, `tracestate`, `X-Correlation-Id`.
- Broker: AMQP headers `traceparent`, `tracestate`, `correlationId`, `eventType`.
- Outbox: columnas `traceparent` y `tracestate`.

Metricas custom:

- `finbank_broker_messages_published_total`.
- `finbank_broker_publish_failures_total`.
- `finbank_broker_messages_processed_total`.
- `finbank_broker_messages_duplicated_total`.
- `finbank_broker_consumer_retries_total`.
- `finbank_broker_messages_dlq_total`.

## 9. Paso 5 - ADR

El Paso 5 documenta decisiones de arquitectura en `docs/adr-finbank.md`. Las decisiones cubren:

- Modulos extraidos.
- Gateway.
- Broker.
- Bases por servicio.
- Consistencia distribuida.
- Arquitectura interna.
- Observabilidad.
- Contratos de eventos.
- Migracion sin downtime.

## 10. Diagramas Mermaid

### Diagrama de arquitectura general

```mermaid
flowchart TD
    C[Cliente] --> G[Nginx Gateway]
    G -->|/auth /accounts /transfers resto| M[ModularBank monolito remanente]
    G -->|/notifications /api/notifications| N[notifications-service]
    G -->|/audit /api/audit| A[audit-service]

    M --> MDB[(PostgreSQL modular_bank)]
    N --> NDB[(PostgreSQL notifications_service)]
    A --> ADB[(PostgreSQL audit_service)]

    M -->|POST /internal/notifications| N
    N -->|Outbox + NotificationCreated| R[(RabbitMQ)]
    R -->|audit.notification-created| A
    R -->|fallos| DLQ[(audit.notification-created.dlq)]

    M -. OTLP .-> J[Jaeger]
    N -. OTLP .-> J
    A -. OTLP .-> J
    P[Prometheus] --> M
    P --> N
    P --> A
    P --> R
    P --> GX[Nginx exporter]
    GF[Grafana] --> P
```

### Diagrama de comunicacion sincrona

```mermaid
sequenceDiagram
    participant C as Cliente
    participant G as Gateway
    participant M as ModularBank
    participant N as notifications-service
    participant A as audit-service

    C->>G: HTTP request
    alt Auth/Accounts/Transfers
        G->>M: Proxy al monolito
    else Notifications
        G->>N: Proxy a notifications-service
    else Audit
        G->>A: Proxy a audit-service
    end
    M->>N: POST /internal/notifications cuando Notifications:Mode=Remote
```

### Diagrama de eventos

```mermaid
flowchart LR
    N[notifications-service] --> O[(notifications.outbox_messages)]
    OP[OutboxPublisherService] --> O
    OP -->|NotificationCreatedEventV1| EX[Exchange finbank.events]
    EX -->|routing key notifications.created| Q[Queue audit.notification-created]
    Q --> A[audit-service consumer]
    A --> AL[(audit.audit_logs)]
    A --> PM[(audit.processed_messages)]
    A -->|invalid/retries agotados| DLX[finbank.events.dlx]
    DLX --> DLQ[audit.notification-created.dlq]
```

### Diagrama de resiliencia

```mermaid
sequenceDiagram
    participant N as notifications-service
    participant DB as notifications DB
    participant O as OutboxPublisher
    participant R as RabbitMQ
    participant A as audit-service
    participant DLQ as DLQ

    N->>DB: Insert notification + outbox en transaccion
    O->>DB: Leer outbox pendiente
    O->>R: Publish persistente
    O->>DB: Marcar published_at_utc
    R-->>A: Deliver
    A->>A: Validar contrato
    A->>A: Verificar idempotencia
    alt Procesa ok
        A-->>R: ACK
    else Falla temporal
        A->>A: Backoff exponencial
        A->>R: Republicar con x-retry-count
        A-->>R: ACK original
    else Invalido o retries agotados
        A->>DLQ: Publicar con x-error-reason
        A-->>R: ACK original
    end
```

### Diagrama de observabilidad

```mermaid
flowchart TD
    M[modular-bank] -->|OTLP traces/metrics| J[Jaeger]
    N[notifications-service] -->|OTLP traces/metrics| J
    A[audit-service] -->|OTLP traces/metrics| J

    P[Prometheus] -->|scrape /metrics| M
    P -->|scrape /metrics| N
    P -->|scrape /metrics| A
    P -->|scrape 9113| GX[Nginx exporter]
    P -->|scrape 15692| R[RabbitMQ]

    GF[Grafana] --> P
    G[Nginx Gateway] -->|JSON logs + trace headers| STDOUT[(stdout)]
    M -->|Serilog JSON| STDOUT
    N -->|Serilog JSON| STDOUT
    A -->|Serilog JSON| STDOUT
```

## 11. Evidencias tecnicas

Evidencias disponibles:

- Docker Compose levanta servicios de aplicacion, bases, RabbitMQ, gateway y observabilidad.
- Builds de `modular-bank`, `notifications-service` y `audit-service` pasaron.
- Suite `tests/ModularBank.Tests` paso con 12 pruebas.
- Prueba real de observabilidad:
  - TraceId `93a555a7b56a21071abf883398625de1`.
  - CorrelationId `212fdbdc-f8ee-494a-9b88-b8eb1d997f3b`.
  - NotificationId `e73c31d3-fb12-4a65-94b4-5e363927172f`.
  - Jaeger mostro spans HTTP, EF Core, RabbitMQ publish y consume.
  - Prometheus mostro eventos published/processed.

## 12. Comandos para levantar el ambiente

```powershell
docker compose up --build -d
docker compose ps
```

URLs:

- Gateway: `http://localhost:8080`.
- ModularBank: `http://localhost:5235`.
- Notifications: `http://localhost:5236`.
- Audit: `http://localhost:5237`.
- RabbitMQ UI: `http://localhost:15672`, `bank / bank`.
- Jaeger: `http://localhost:16686`.
- Prometheus: `http://localhost:9090`.
- Grafana: `http://localhost:3000`, `bank / bank`.

## 13. Comandos para probar

Builds:

```powershell
dotnet build .\src\ModularBank\ModularBank.csproj
dotnet build .\notifications-service\NotificationsService.csproj
dotnet build .\audit-service\AuditService.csproj
```

Tests:

```powershell
dotnet test .\tests\ModularBank.Tests\ModularBank.Tests.csproj --no-restore
```

Health:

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

Prueba de evento:

```powershell
$correlationId = [guid]::NewGuid().ToString()
Invoke-RestMethod -Method Post `
  -Uri http://localhost:5236/internal/notifications `
  -ContentType 'application/json' `
  -Body (@{
    userId = [guid]::NewGuid()
    type = "AccountCreated"
    payload = @{
      message = "Architecture validation"
      correlationId = $correlationId
    }
  } | ConvertTo-Json -Depth 5)
```

Consultas de evidencia:

```powershell
docker compose exec notifications-postgres psql -U bank -d notifications_service `
  -c "select event_type, routing_key, published_at_utc, publish_attempts from notifications.outbox_messages order by created_at_utc desc limit 5;"

docker compose exec audit-postgres psql -U bank -d audit_service `
  -c "select action, processed_event_id, created_at from audit.audit_logs order by created_at desc limit 5;"

docker compose exec audit-postgres psql -U bank -d audit_service `
  -c "select event_id, event_type, consumer, processed_at_utc from audit.processed_messages order by processed_at_utc desc limit 5;"
```

## 14. Limitaciones conocidas

- `/internal/notifications` no esta protegido con autenticacion servicio-a-servicio.
- Gateway Nginx no genera spans propios.
- `EnsureCreated` y SQL defensivo no reemplazan migraciones productivas.
- `AuditLogCreatedEventV1` no tiene flujo activo.
- No existe OpenTelemetry Collector dedicado.
- `/metrics` no esta protegido.
- No hay scripts automatizados de migracion historica/backfill.
- `accounts` y `transfers` siguen en el monolito por criticidad.
- La transaccion de transferencias no cubre atomicamente todos los DbContexts involucrados.
- Hay DTOs legados de eventos en `Application/DTOs` que no representan el contrato activo.

## 15. Proximos pasos

- Proteger endpoints internos.
- Reemplazar `EnsureCreated` por migraciones EF Core versionadas en microservicios.
- Agregar OpenTelemetry Collector.
- Centralizar logs con Loki o ELK.
- Automatizar migracion historica de datos.
- Implementar retry diferido con TTL/exchanges dedicados.
- Evaluar Saga para operaciones financieras que crucen boundaries.
- Definir estrategia futura para extraer o no `accounts`, `transfers` y `auth`.
