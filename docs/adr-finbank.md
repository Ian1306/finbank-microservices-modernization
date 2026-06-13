# ADR FinBank - Documentacion de decisiones de arquitectura

Este documento registra decisiones de arquitectura tomadas en el repositorio `modular-bank-dotnet` para el Reto Practico #4 FinBank. Las decisiones se basan en el codigo, configuracion y documentacion existente.

## ADR-001 - Eleccion del primer modulo extraido

**Estado:** Aprobado

### Contexto

El sistema partia de un monolito modular con modulos Auth, Accounts, Transfers, Notifications y Audit. La primera extraccion debia reducir riesgo y permitir aplicar Strangler Fig sin comprometer saldos bancarios.

### Opciones evaluadas

- Extraer `notifications`.
- Extraer `audit`.
- Extraer `accounts`.
- Extraer `transfers`.

### Decision

Se selecciono `notifications` como primer microservicio extraido y se creo `notifications-service`.

### Consecuencias positivas

- Bajo riesgo transaccional comparado con `accounts` y `transfers`.
- Permite rollback porque el modulo local permanece en el monolito.
- Permite enrutar lecturas por gateway y escrituras remotas desde el monolito.
- Facilita demostrar Strangler Fig.

### Consecuencias negativas / deuda tecnica

- El monolito conserva implementacion local, aumentando duplicidad temporal.
- El endpoint interno `/internal/notifications` queda pendiente de proteccion fuerte.
- La migracion historica de notificaciones no esta automatizada.

## ADR-002 - Eleccion del segundo modulo extraido

**Estado:** Aprobado

### Contexto

El segundo modulo debia demostrar comunicacion asincrona sin afectar la consistencia fuerte de operaciones bancarias criticas.

### Opciones evaluadas

- Extraer `audit`.
- Extraer `accounts`.
- Extraer `transfers`.
- Extraer `auth`.

### Decision

Se selecciono `audit` como segundo microservicio y se creo `audit-service`.

### Consecuencias positivas

- Audit encaja naturalmente como consumidor de eventos.
- Permite trazabilidad regulatoria sin bloquear el flujo principal.
- Introduce comunicacion asincrona con RabbitMQ.
- Mantiene `accounts` y `transfers` dentro del monolito para reducir riesgo.

### Consecuencias negativas / deuda tecnica

- La auditoria de eventos externos queda eventualmente consistente.
- El modulo Audit local permanece en el monolito como fallback.
- Hay que operar broker, cola, DLQ e idempotencia.

## ADR-003 - Eleccion del API Gateway / Reverse Proxy

**Estado:** Aprobado

### Contexto

La migracion Strangler Fig requiere un punto de entrada capaz de enrutar trafico entre el monolito remanente y los microservicios extraidos.

### Opciones evaluadas

- Nginx como reverse proxy.
- YARP en .NET.
- Envoy.
- Exponer todos los servicios directamente sin gateway.

### Decision

Se uso Nginx (`gateway/nginx.conf`) como API Gateway / reverse proxy.

### Consecuencias positivas

- Configuracion simple y explicita.
- Permite enrutar `/notifications` y `/audit` a servicios extraidos.
- Mantiene el resto del trafico hacia el monolito.
- Expone logs JSON y `nginx_status` para metricas.

### Consecuencias negativas / deuda tecnica

- Nginx no crea spans OpenTelemetry en la configuracion actual.
- La generacion de `X-Correlation-Id` usa `$request_id`, no una politica avanzada.
- No se implementan politicas de rate limiting, autenticacion centralizada ni circuit breaker en gateway.

## ADR-004 - Eleccion del Message Broker

**Estado:** Aprobado

### Contexto

La comunicacion entre `notifications-service` y `audit-service` requiere desacoplamiento, entrega durable y capacidad de ACK/NACK.

### Opciones evaluadas

- RabbitMQ.
- Apache Kafka.
- Azure Service Bus / broker administrado.
- HTTP sincrono entre servicios.

### Decision

Se uso RabbitMQ con exchange `finbank.events`, routing key `notifications.created`, queue `audit.notification-created` y DLQ `audit.notification-created.dlq`.

### Consecuencias positivas

- Facilita mensajeria durable.
- Soporta ACK manual y reintentos controlados.
- Permite exchange, routing keys, DLQ y management UI.
- Es suficiente para el flujo actual de eventos.

### Consecuencias negativas / deuda tecnica

- Aumenta complejidad operativa.
- Requiere manejo explicito de idempotencia.
- El retry actual no usa colas con TTL; espera dentro del consumer y republica.

## ADR-005 - Base de datos del primer microservicio

**Estado:** Aprobado

### Contexto

`notifications-service` necesitaba autonomia de persistencia y separacion del monolito para cumplir Database-per-Service.

### Opciones evaluadas

- Reusar `modular_bank`.
- Crear base exclusiva PostgreSQL.
- Usar otro motor de datos.

### Decision

Se creo PostgreSQL exclusivo `notifications_service` con schema `notifications`.

### Consecuencias positivas

- Aislamiento de datos.
- Evolucion independiente de schema.
- Base clara para migracion progresiva desde el monolito.
- Permite tabla `notifications.outbox_messages` propia.

### Consecuencias negativas / deuda tecnica

- No existe migracion historica automatizada.
- Se usan `EnsureCreated` y SQL defensivo en runtime.
- Se requiere operar una base adicional.

## ADR-006 - Base de datos del segundo microservicio

**Estado:** Aprobado

### Contexto

`audit-service` necesitaba persistencia propia para auditoria y control de idempotencia.

### Opciones evaluadas

- Reusar `modular_bank`.
- Crear base exclusiva PostgreSQL.
- Persistir auditoria en el broker o en archivos.

### Decision

Se creo PostgreSQL exclusivo `audit_service` con schema `audit`.

### Consecuencias positivas

- Aisla auditoria del monolito.
- Permite tablas `audit.audit_logs` y `audit.processed_messages`.
- Facilita idempotencia por consumidor.

### Consecuencias negativas / deuda tecnica

- Aumenta cantidad de bases operadas.
- Se requiere estrategia de backup y retencion especifica para auditoria.
- Se usan `EnsureCreated` y SQL defensivo en runtime.

## ADR-007 - Patron de consistencia distribuida

**Estado:** Aprobado

### Contexto

La creacion de una notificacion y su auditoria no deben depender de una transaccion distribuida entre servicios.

### Opciones evaluadas

- Transaccion distribuida 2PC.
- Publicacion directa despues del commit.
- Outbox Pattern.
- Saga completa.

### Decision

Se implemento Outbox Pattern en `notifications-service` y consumo asincrono idempotente en `audit-service`.

### Consecuencias positivas

- Reduce perdida de eventos si RabbitMQ falla despues de guardar la notificacion.
- Evita transacciones distribuidas.
- Permite consistencia eventual controlada.
- Deja evidencia persistente de mensajes pendientes/publicados.

### Consecuencias negativas / deuda tecnica

- La auditoria no es inmediata.
- Requiere proceso background `OutboxPublisherService`.
- Requiere monitorear mensajes pendientes y fallidos.
- No cubre por completo la atomicidad de transferencias entre cuentas e historial.

## ADR-008 - Arquitectura interna de los microservicios

**Estado:** Aprobado

### Contexto

Los microservicios debian mantener separacion de responsabilidades y ser faciles de evolucionar.

### Opciones evaluadas

- Minimal API con acceso directo a EF Core.
- Clean Architecture / Hexagonal ligera.
- Arquitectura por capas tradicional.

### Decision

Se uso Clean Architecture / Hexagonal ligera con capas `Api`, `Application`, `Domain` e `Infrastructure`, puertos en Application e implementaciones en Infrastructure.

### Consecuencias positivas

- Separacion entre casos de uso, dominio y persistencia.
- Repositorios e interfaces facilitan pruebas y sustitucion.
- CQRS ligero separa comandos y queries.

### Consecuencias negativas / deuda tecnica

- Mayor cantidad de archivos para servicios pequenos.
- No todos los DTOs antiguos fueron eliminados; hay residuos legados de eventos previos.
- Falta formalizar politicas de validacion en todos los comandos.

## ADR-009 - Stack de observabilidad

**Estado:** Aprobado

### Contexto

La arquitectura distribuida requiere trazabilidad entre HTTP, outbox, RabbitMQ, consumer y bases de datos.

### Opciones evaluadas

- Logging basico solamente.
- OpenTelemetry + Jaeger + Prometheus + Grafana.
- Stack administrado externo.
- ELK/Loki para logs centralizados.

### Decision

Se implemento Serilog JSON, OpenTelemetry, Jaeger, Prometheus, Grafana, RabbitMQ Prometheus plugin y Nginx exporter.

### Consecuencias positivas

- Permite trazas distribuidas con `traceparent`.
- Permite metricas por servicio y broker.
- Dashboard Grafana provisionado.
- Logs estructurados con `TraceId`, `SpanId`, `CorrelationId`, `ServiceName` y `Environment`.

### Consecuencias negativas / deuda tecnica

- No hay OpenTelemetry Collector dedicado.
- `/metrics` no esta protegido.
- Gateway Nginx no crea spans propios.
- Falta centralizar logs en Loki/ELK.

## ADR-010 - Contrato de eventos y versionamiento

**Estado:** Aprobado

### Contexto

Los eventos estaban duplicados por servicio y podian divergir.

### Opciones evaluadas

- Mantener DTOs duplicados.
- Crear paquete/proyecto compartido de contratos.
- Usar schema registry externo.

### Decision

Se creo `building-blocks/Contracts` con eventos V1: `IntegrationEventV1`, `NotificationCreatedEventV1` y `AuditLogCreatedEventV1`.

### Consecuencias positivas

- Contratos compartidos y versionados.
- Metadata uniforme: `EventId`, `EventType`, `EventVersion`, `OccurredAtUtc`, `CorrelationId`, `Source`.
- Permite versionamiento compatible/incompatible.

### Consecuencias negativas / deuda tecnica

- Acopla productores y consumidores al proyecto compartido.
- `AuditLogCreatedEventV1` esta definido pero no usado en flujo real.
- No existe schema registry ni validacion formal externa.

## ADR-011 - Estrategia de migracion de datos sin downtime

**Estado:** En revision

### Contexto

La extraccion de modulos requiere mover datos sin interrumpir el sistema.

### Opciones evaluadas

- Big bang migration.
- Migracion progresiva con Strangler Fig.
- Escritura dual temporal.
- Mantener modulos duplicados indefinidamente.

### Decision

Se documento una estrategia progresiva: desplegar microservicio con base vacia, mantener modulo original como fallback, activar modo remoto, migrar historico, validar conteos y cambiar rutas del gateway.

### Consecuencias positivas

- Reduce riesgo de downtime.
- Mantiene rollback con gateway y `Notifications:Mode=Local`.
- Permite validar datos antes de retirar modulo original.

### Consecuencias negativas / deuda tecnica

- La estrategia esta documentada, no automatizada.
- No hay scripts de backfill ni reconciliacion.
- La convivencia temporal incrementa complejidad.

## Analisis de Trade-offs

### 1. La consistencia eventual introducida por la comunicacion asincrona es aceptable para todas las operaciones bancarias de FinBank?

No. Es aceptable para notificaciones y auditoria derivada de eventos donde un retraso corto no altera saldos ni autorizaciones. No debe asumirse aceptable para todas las operaciones bancarias.

### 2. Existen operaciones donde no deberia aplicarse consistencia eventual?

Si. Debito, credito, validacion de propiedad de cuenta, disponibilidad de fondos y registro transaccional critico no deben depender solo de consistencia eventual. En esas operaciones se requiere consistencia fuerte o patrones transaccionales cuidadosamente disenados.

### 3. En que operaciones fue necesario sacrificar disponibilidad para mantener consistencia?

En la logica de transferencias, las operaciones de debito/credito validan propiedad y fondos antes de completar. Si no se puede confirmar la operacion, se responde error. El codigo mantiene `accounts` y `transfers` dentro del monolito precisamente para evitar degradar la consistencia de saldos durante esta fase.

### 4. Que decisiones son reversibles y cuales son dificiles de revertir?

Reversibles:

- `Notifications:Mode=Remote` puede volver a `Local`.
- Rutas de Nginx pueden volver al monolito.
- El stack de observabilidad puede cambiarse sin alterar dominio.
- Dashboard Prometheus/Grafana puede evolucionar.

Dificiles de revertir:

- Separar bases de datos con datos productivos.
- Adoptar contratos de eventos consumidos por otros servicios.
- Cambiar semantics de idempotencia y outbox una vez que existan eventos historicos.
- Extraer `accounts` o `transfers` sin una estrategia robusta de consistencia.

### 5. El incremento de complejidad operativa esta justificado?

Para el reto y para los modulos seleccionados, si. La complejidad adicional se justifica porque se demuestra desacoplamiento, resiliencia, trazabilidad y escalabilidad evolutiva sin tocar primero los modulos mas criticos. En produccion, esta complejidad exige monitoreo, runbooks, seguridad de endpoints internos y automatizacion de migraciones.

### 6. Hubo modulos que se consideraron no extraer? Por que?

Si. `accounts` y `transfers` no se extrajeron porque concentran saldos, debitos, creditos y consistencia transaccional. `auth` tampoco se extrajo; se mantiene como capacidad central del monolito con JWT compartido durante esta etapa.
