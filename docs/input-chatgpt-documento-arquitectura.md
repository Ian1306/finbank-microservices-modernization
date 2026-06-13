# Prompt de entrada para ChatGPT - Documento final de arquitectura FinBank

Actua como arquitecto senior .NET especializado en microservicios, arquitectura distribuida, sistemas bancarios, documentacion tecnica y ADR. Debes generar un documento final de arquitectura para el Reto Practico #4 FinBank usando exclusivamente la informacion real del repositorio `modular-bank-dotnet`.

No inventes funcionalidades, decisiones, servicios, consumidores, endpoints ni evidencias. Si una capacidad existe parcialmente, documentala como parcial. Si algo esta pendiente, documentalo como pendiente.

## 1. Estado actual real del proyecto

El proyecto inicio como un monolito modular bancario en `src/ModularBank` y actualmente esta en una arquitectura hibrida:

- Monolito remanente: `src/ModularBank`.
- Primer microservicio extraido: `notifications-service`.
- Segundo microservicio extraido: `audit-service`.
- API Gateway / reverse proxy: Nginx en `gateway/nginx.conf`.
- Broker: RabbitMQ en `docker-compose.yml`.
- Observabilidad: OpenTelemetry, Serilog, Jaeger, Prometheus, Grafana, RabbitMQ Prometheus plugin y Nginx exporter.
- Contratos compartidos de eventos: `building-blocks/Contracts`.

El monolito remanente conserva modulos internos:

- Auth.
- Accounts.
- Transfers.
- Notifications local como fallback.
- Audit local como fallback.

`notifications-service` y `audit-service` tienen bases de datos PostgreSQL exclusivas, pero el monolito conserva su propia base `modular_bank`.

## 2. Tecnologias detectadas

- .NET 10 / ASP.NET Core Minimal APIs.
- C# con nullable habilitado.
- Entity Framework Core.
- Npgsql / PostgreSQL.
- JWT Bearer Authentication.
- RabbitMQ.Client 7.2.1.
- RabbitMQ Management UI.
- RabbitMQ Prometheus plugin.
- Nginx 1.27 Alpine como gateway.
- Docker Compose.
- Serilog para logs JSON.
- OpenTelemetry para traces y metricas.
- Jaeger all-in-one con OTLP habilitado.
- Prometheus.
- Grafana con datasource y dashboard provisionados.
- xUnit.
- Microsoft.AspNetCore.Mvc.Testing.
- Testcontainers PostgreSQL.
- Swashbuckle/OpenAPI.

Paquetes relevantes por servicio:

- `src/ModularBank/ModularBank.csproj`: BCrypt, FluentValidation.AspNetCore, JwtBearer, EF Core Design, Npgsql EF Core, OpenTelemetry, Serilog, Swashbuckle, System.IdentityModel.Tokens.Jwt.
- `notifications-service/NotificationsService.csproj`: JwtBearer, EF Core Design, Npgsql EF Core, RabbitMQ.Client, OpenTelemetry, Serilog, Swashbuckle, referencia a `building-blocks/Contracts`.
- `audit-service/AuditService.csproj`: JwtBearer, EF Core, EF Core Design, Npgsql EF Core, RabbitMQ.Client, OpenTelemetry, Serilog, Swashbuckle, referencia a `building-blocks/Contracts`.

## 3. Estructura real del repositorio

Estructura principal:

```text
src/ModularBank/
notifications-service/
audit-service/
building-blocks/Contracts/
gateway/nginx.conf
observability/prometheus/prometheus.yml
observability/grafana/
tests/ModularBank.Tests/
docs/
docker-compose.yml
README.md
```

Documentos previos existentes:

- `docs/paso-1-strangler-fig-notifications.md`
- `docs/paso-2-segunda-extraccion-comunicacion-asincrona.md`
- `docs/paso-3-resiliencia-contratos-eventos.md`
- `docs/paso-4-observabilidad-trazabilidad.md`

## 4. Componentes existentes

### Monolito remanente

Ruta: `src/ModularBank`.

Responsabilidades reales:

- Auth: endpoints `/auth/register`, `/auth/login`, `/auth/refresh`.
- Accounts: endpoints bajo `/accounts`.
- Transfers: endpoints bajo `/transfers`.
- Notifications local: endpoint `/notifications` y servicio local como fallback.
- Audit local: endpoint `/audit` y servicio local como fallback.

El monolito usa `Notifications:Mode` para elegir entre implementacion local y remota. En Docker Compose esta configurado:

```text
Notifications__Mode=Remote
Notifications__RemoteBaseUrl=http://notifications-service:8080
```

El modulo `Transfers` llama a `INotificationsService` y `IAuditService` despues de ejecutar una transferencia. En el codigo existe una nota tecnica indicando que debit/credit sobre cuentas no estan cubiertos por la misma transaccion de `TransfersDbContext`; para produccion se recomienda Saga u outbox.

### notifications-service

Ruta: `notifications-service`.

Capas reales:

- `Domain`: `Notification`, `NotificationType`.
- `Application`: commands, queries, handlers, DTOs y puertos.
- `Infrastructure`: EF Core, repositorio, RabbitMQ publisher, Outbox publisher, observabilidad.
- `Api`: endpoints HTTP.

Endpoints reales:

- `GET /notifications`: protegido por JWT, devuelve notificaciones del usuario autenticado.
- `POST /internal/notifications`: endpoint interno no protegido por JWT; crea notificacion y outbox message.
- `/health`: health checks de DB y RabbitMQ.
- `/metrics`: metricas OpenTelemetry/Prometheus.

Base de datos:

- Servicio Docker: `notifications-postgres`.
- DB: `notifications_service`.
- Schema: `notifications`.
- Tablas reales:
  - `notifications.notifications`.
  - `notifications.outbox_messages`.

### audit-service

Ruta: `audit-service`.

Capas reales:

- `Domain`: `AuditLog`, `AuditActionType`.
- `Application`: commands, queries, handlers, DTOs y puerto `IAuditLogRepository`.
- `Infrastructure`: EF Core, repositorio, RabbitMQ consumer, observabilidad.
- `Api`: endpoint HTTP.

Endpoints reales:

- `GET /audit`: protegido por JWT, devuelve auditorias del usuario autenticado.
- `/health`: health checks de DB y RabbitMQ.
- `/metrics`: metricas OpenTelemetry/Prometheus.

Base de datos:

- Servicio Docker: `audit-postgres`.
- DB: `audit_service`.
- Schema: `audit`.
- Tablas reales:
  - `audit.audit_logs`.
  - `audit.processed_messages`.

### API Gateway / Reverse Proxy

Archivo: `gateway/nginx.conf`.

Rutas reales:

- `/api/notifications` y `/notifications` hacia `notifications-service`.
- `/api/audit` y `/audit` hacia `audit-service`.
- Resto del trafico hacia `modular-bank`.
- `/nginx_status` para exporter de metricas.

El gateway reenvia:

- `traceparent`.
- `tracestate`.
- `X-Correlation-Id` usando `$request_id`.

El gateway genera logs JSON en `access_log`, pero no genera spans propios de OpenTelemetry.

### Broker

RabbitMQ en `docker-compose.yml`.

Configuracion real:

- Imagen: `rabbitmq:3-management`.
- Usuario/password: `bank / bank`.
- AMQP: `localhost:5672`.
- Management UI: `http://localhost:15672`.
- Prometheus metrics: `localhost:15692`.
- Exchange principal: `finbank.events`.
- Routing key activa: `notifications.created`.
- Queue activa: `audit.notification-created`.
- Dead letter exchange: `finbank.events.dlx`.
- Dead letter queue: `audit.notification-created.dlq`.
- Dead letter routing key: `notifications.created.dead`.

### Bases de datos

Servicios Docker reales:

- `postgres`: DB `modular_bank`, puerto host `5433`.
- `notifications-postgres`: DB `notifications_service`, puerto host `5434`.
- `audit-postgres`: DB `audit_service`, puerto host `5435`.

El monolito usa schemas separados dentro de `modular_bank`:

- `auth`.
- `accounts`.
- `transfers`.
- `notifications`.
- `audit`.

### Observabilidad

Componentes reales:

- Serilog JSON en `stdout`.
- OpenTelemetry tracing y metricas en los tres servicios .NET.
- Jaeger en `http://localhost:16686`.
- Prometheus en `http://localhost:9090`.
- Grafana en `http://localhost:3000`, credenciales `bank / bank`.
- Nginx exporter en `http://localhost:9113/metrics`.
- RabbitMQ metrics en `http://localhost:15692/metrics`.

Prometheus scrapea:

- `modular-bank:8080/metrics`.
- `notifications-service:8080/metrics`.
- `audit-service:8080/metrics`.
- `gateway-metrics:9113`.
- `rabbitmq:15692`.

## 5. Flujo real de arquitectura

Flujo sincrono principal:

1. Cliente llama al gateway `http://localhost:8080`.
2. Nginx enruta:
   - notifications/audit a los microservicios.
   - el resto al monolito.
3. El monolito procesa Auth, Accounts y Transfers.
4. Cuando `Notifications:Mode=Remote`, el monolito llama por HTTP a `notifications-service` usando `HttpNotificationsService`.
5. `notifications-service` persiste notificacion y outbox.

Flujo asincrono:

1. `notifications-service` crea `NotificationCreatedEventV1`.
2. Guarda el evento en `notifications.outbox_messages`.
3. `OutboxPublisherService` publica el evento en RabbitMQ.
4. RabbitMQ entrega a `audit-service` por `audit.notification-created`.
5. `audit-service` valida contrato, verifica idempotencia y crea auditoria.
6. `audit-service` registra `processed_messages`.
7. Si el evento es invalido o agota retries, se envia a DLQ.

## 6. Modulos extraidos y razon

Primer modulo extraido: `notifications`.

Razon real documentada: bajo riesgo transaccional frente a modulos criticos como `accounts` o `transfers`; responsabilidad orientada a alertas y comunicacion al cliente; buena candidata para Strangler Fig y rollback.

Segundo modulo extraido: `audit`.

Razon real documentada: trazabilidad regulatoria, relacion natural con eventos de negocio, consumo asincrono de eventos y bajo impacto directo sobre consistencia fuerte de saldos.

No se extrajeron:

- `accounts`: conserva saldos y consistencia fuerte.
- `transfers`: orquesta debito, credito, historial, notificacion y auditoria; es mas riesgoso.
- `auth`: se mantiene centralizado con JWT compartido.

## 7. Comunicacion sincrona y asincrona

Sincrona:

- Cliente -> Gateway.
- Gateway -> monolito.
- Gateway -> `notifications-service`.
- Gateway -> `audit-service`.
- Monolito -> `notifications-service` via HTTP `POST /internal/notifications`.
- Lecturas `GET /notifications` y `GET /audit`.

Asincrona:

- `notifications-service` -> RabbitMQ -> `audit-service`.
- Evento: `NotificationCreated`.

No existe hoy un consumidor real para `AuditLogCreated`.

## 8. Eventos reales

Contratos en `building-blocks/Contracts/Events`:

- `IntegrationEventV1`: base con `eventId`, `eventType`, `eventVersion`, `occurredAtUtc`, `correlationId`, `source`.
- `NotificationCreatedEventV1`: contrato activo.
- `AuditLogCreatedEventV1`: contrato creado/reservado, no publicado en el flujo actual.

Evento activo:

```text
eventType: NotificationCreated
eventVersion: 1.0
source: notifications-service
routingKey: notifications.created
exchange: finbank.events
consumer: audit-service
queue: audit.notification-created
```

Payload real de `NotificationCreatedEventV1`:

- `notificationId`.
- `userId`.
- `title`.
- `message`.
- `type`.

## 9. Productores y consumidores reales

Productor real:

- `notifications-service`.
- Clase: `CreateNotificationCommandHandler` crea `NotificationCreatedEventV1`.
- Clase: `OutboxPublisherService` publica pendientes.
- Clase: `RabbitMqEventPublisher` publica a RabbitMQ.

Consumidor real:

- `audit-service`.
- Clase: `RabbitMqNotificationCreatedConsumer`.
- Consume `NotificationCreatedEventV1`.
- Crea auditoria con accion `NOTIFICATION_CREATED`.

Consumidor no existente:

- No hay consumidor para `AuditLogCreatedEventV1`.

## 10. Patrones de resiliencia implementados

- Outbox Pattern en `notifications-service`.
- Publicacion persistente en RabbitMQ.
- Consumer con ACK manual.
- Retry finito con backoff exponencial en `audit-service`.
- Header `x-retry-count`.
- DLQ para contratos invalidos, JSON invalido o retries agotados.
- Headers DLQ: `x-error-reason`, `x-dead-lettered-at-utc`.
- Idempotencia por `event_id` + `consumer` en `audit.processed_messages`.
- Indice unico en `audit.audit_logs.processed_event_id`.
- Health checks de DB y RabbitMQ.

Limitacion importante: el retry actual espera con `Task.Delay` dentro del consumer y republica al exchange principal; para produccion se recomienda retry diferido con TTL/exchange dedicado.

## 11. Observabilidad implementada

- Logs JSON con Serilog.
- Propiedades de log: `ServiceName`, `Environment`, `TraceId`, `SpanId`, `CorrelationId`.
- OpenTelemetry:
  - ASP.NET Core inbound HTTP.
  - HttpClient outbound.
  - EF Core.
  - Runtime metrics.
  - RabbitMQ producer/consumer con `ActivitySource` custom `FinBank.Messaging`.
- Propagacion W3C:
  - HTTP: `traceparent`, `tracestate`.
  - AMQP headers: `traceparent`, `tracestate`, `correlationId`, `eventType`.
- Outbox guarda `traceparent` y `tracestate`.
- `/metrics` por servicio.
- Dashboard Grafana: `FinBank Observability`.
- Prometheus scrape config.
- Jaeger para trazas.

Metricas custom reales:

- `finbank_broker_messages_published_total`.
- `finbank_broker_publish_failures_total`.
- `finbank_broker_messages_processed_total`.
- `finbank_broker_messages_duplicated_total`.
- `finbank_broker_consumer_retries_total`.
- `finbank_broker_messages_dlq_total`.

## 12. Diagramas Mermaid que debe generar ChatGPT

Genera como minimo:

1. Diagrama de arquitectura general:
   - Cliente.
   - Gateway.
   - Monolito.
   - `notifications-service`.
   - `audit-service`.
   - RabbitMQ.
   - Tres PostgreSQL.
   - Stack observability.

2. Diagrama de comunicacion sincrona:
   - Cliente -> Gateway -> servicios.
   - Monolito -> notifications-service.

3. Diagrama de eventos:
   - NotificationCreated desde outbox hasta audit.
   - Exchange, routing key, queue y DLQ.

4. Diagrama de resiliencia:
   - Outbox.
   - Retry.
   - Idempotency.
   - DLQ.

5. Diagrama de observabilidad:
   - Servicios .NET -> Jaeger.
   - Prometheus -> servicios/gateway/rabbitmq.
   - Grafana -> Prometheus.

6. Secuencia end-to-end:
   - Request HTTP.
   - Creacion de notificacion.
   - Outbox.
   - RabbitMQ.
   - Auditoria.
   - Trazas y metricas.

## 13. Evidencias que debe mencionar ChatGPT

Evidencias reales ya ejecutadas o documentadas:

- `docker compose up --build -d` levanta monolito, microservicios, RabbitMQ, PostgreSQL, gateway y observabilidad.
- `docker compose ps` mostro contenedores activos.
- Build de los tres servicios .NET paso.
- `dotnet test .\tests\ModularBank.Tests\ModularBank.Tests.csproj --no-restore` paso con 12 tests.
- Prueba real de observabilidad genero:
  - TraceId `93a555a7b56a21071abf883398625de1`.
  - CorrelationId `212fdbdc-f8ee-494a-9b88-b8eb1d997f3b`.
  - NotificationId `e73c31d3-fb12-4a65-94b4-5e363927172f`.
- La prueba registro:
  - fila en `notifications.outbox_messages`.
  - fila en `audit.audit_logs`.
  - traza en Jaeger con spans HTTP, EF Core, RabbitMQ publish y RabbitMQ consume.
  - metricas Prometheus `finbank_broker_messages_published_total = 1` y `finbank_broker_messages_processed_total = 1`.

Evidencias recomendadas para capturas:

- RabbitMQ UI con exchange, queue y DLQ.
- Jaeger con traza distribuida.
- Prometheus targets UP.
- Grafana dashboard `FinBank Observability`.
- Logs JSON correlacionados.
- Queries SQL sobre outbox, audit logs y processed messages.

## 14. Limitaciones y pendientes transparentes

- `/internal/notifications` no tiene autenticacion servicio-a-servicio; debe protegerse con mTLS, token interno o red privada estricta.
- `EnsureCreated` y SQL defensivo se usan en microservicios; produccion deberia usar migraciones EF Core versionadas.
- Gateway Nginx no crea spans propios, solo reenvia headers y expone logs/metricas.
- `AuditLogCreatedEventV1` existe como contrato reservado, pero no tiene productor/consumidor activo.
- Hay DTOs antiguos de eventos en carpetas `Application/DTOs`; el flujo actual usa `FinBank.Contracts.Events.*V1`.
- No existe OpenTelemetry Collector dedicado; los servicios exportan directo a Jaeger.
- `/metrics` no esta protegido.
- La instrumentacion EF Core puede exponer detalles de consultas si se configura indebidamente; debe revisarse para datos sensibles.
- `accounts` y `transfers` no se extrajeron por criticidad transaccional.
- La transferencia bancaria no esta completamente atomica entre `AccountsDbContext` y `TransfersDbContext`; el codigo recomienda Saga u outbox para produccion.
- No se implemento migracion historica automatizada de datos; se documento estrategia sin downtime.
- No hay autenticacion diferenciada entre servicios ni secretos productivos.

## 15. Instruccion final para ChatGPT

Usa esta informacion y los documentos `docs/adr-finbank.md`, `docs/arquitectura-finbank.md`, `docs/paso-1-strangler-fig-notifications.md`, `docs/paso-2-segunda-extraccion-comunicacion-asincrona.md`, `docs/paso-3-resiliencia-contratos-eventos.md` y `docs/paso-4-observabilidad-trazabilidad.md` para redactar el documento formal final de arquitectura. El resultado debe ser tecnico, claro, verificable y apto para una entrega academica/profesional.
