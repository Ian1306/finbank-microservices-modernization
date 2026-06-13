# Prompt final para ChatGPT - Documento profesional de arquitectura FinBank

Actua como arquitecto senior .NET especializado en microservicios, arquitectura distribuida, sistemas bancarios, ADR, observabilidad y documentacion tecnica.

Necesito que generes un documento final profesional de arquitectura para entregar el Reto Practico #4 FinBank del repositorio `modular-bank-dotnet`.

Usa como fuentes principales estos archivos:

- `docs/input-chatgpt-documento-arquitectura.md`
- `docs/adr-finbank.md`
- `docs/arquitectura-finbank.md`
- `docs/paso-1-strangler-fig-notifications.md`
- `docs/paso-2-segunda-extraccion-comunicacion-asincrona.md`
- `docs/paso-3-resiliencia-contratos-eventos.md`
- `docs/paso-4-observabilidad-trazabilidad.md`

## Reglas obligatorias

- No inventes decisiones no presentes en el proyecto.
- No inventes servicios, endpoints, eventos, tablas, pruebas ni evidencias.
- Si una funcionalidad esta parcial, documentala como parcial.
- Si algo falta, documentalo como pendiente o limitacion.
- Mantén lenguaje tecnico pero claro.
- Enfoca el resultado como entrega academica/profesional.
- Usa los nombres reales del repositorio, archivos, servicios, eventos y rutas.
- No afirmes que `AuditLogCreatedEventV1` esta publicado o consumido; solo existe como contrato reservado.
- No afirmes que el gateway genera spans; Nginx solo reenvia headers, genera logs JSON y expone metricas.
- No ocultes que `/internal/notifications` esta pendiente de proteccion servicio-a-servicio.
- No ocultes que `EnsureCreated` y SQL defensivo deben reemplazarse por migraciones versionadas en produccion.

## Estructura esperada del documento final

Genera un documento con estas secciones:

1. Portada
   - Nombre del proyecto: FinBank - Modular Bank .NET.
   - Tipo de documento: Documento final de arquitectura.
   - Repositorio: `modular-bank-dotnet`.
   - Stack principal: .NET 10, ASP.NET Core, PostgreSQL, RabbitMQ, Nginx, OpenTelemetry, Jaeger, Prometheus, Grafana.

2. Indice

3. Introduccion
   - Explica el contexto del reto.
   - Explica que el sistema evoluciona desde monolito modular hacia arquitectura distribuida.

4. Contexto del negocio
   - Sistema bancario con Auth, Accounts, Transfers, Notifications y Audit.
   - Resalta la criticidad de saldos, transferencias y auditoria.

5. Arquitectura inicial
   - Monolito modular en `src/ModularBank`.
   - Schemas por modulo en PostgreSQL.
   - Dependencias internas mediante interfaces.

6. Arquitectura final actual
   - Arquitectura hibrida.
   - Monolito remanente.
   - `notifications-service`.
   - `audit-service`.
   - Nginx Gateway.
   - RabbitMQ.
   - PostgreSQL por servicio.
   - Observabilidad.

7. Descripcion paso a paso
   - Paso 1: Strangler Fig y extraccion de notifications.
   - Paso 2: extraccion de audit y comunicacion asincrona.
   - Paso 3: contratos, outbox, idempotencia, retry y DLQ.
   - Paso 4: observabilidad y trazabilidad distribuida.
   - Paso 5: ADR y documentacion de decisiones.

8. Componentes tecnicos
   - Monolito remanente.
   - `notifications-service`.
   - `audit-service`.
   - Gateway.
   - Broker.
   - Bases de datos.
   - Observabilidad.

9. Comunicacion sincrona y asincrona
   - Describe rutas HTTP.
   - Describe flujo RabbitMQ.
   - Describe consistencia eventual.

10. Contratos de eventos
    - `IntegrationEventV1`.
    - `NotificationCreatedEventV1`.
    - `AuditLogCreatedEventV1` como contrato reservado/no activo.
    - Versionamiento V1.

11. Resiliencia
    - Outbox Pattern.
    - ACK manual.
    - Retry con backoff exponencial.
    - DLQ.
    - Idempotencia.
    - Health checks.

12. Observabilidad
    - Serilog JSON.
    - OpenTelemetry.
    - Jaeger.
    - Prometheus.
    - Grafana.
    - Nginx exporter.
    - RabbitMQ Prometheus plugin.
    - Propagacion de `traceparent`, `tracestate` y `X-Correlation-Id`.

13. ADR completo
    - Incluye las 11 decisiones de `docs/adr-finbank.md`.
    - Mantén Contexto, Opciones evaluadas, Decision, Consecuencias positivas y Consecuencias negativas/deuda tecnica.

14. Analisis de trade-offs
    - Consistencia eventual.
    - Operaciones donde no aplica consistencia eventual.
    - Sacrificio de disponibilidad por consistencia.
    - Decisiones reversibles y dificiles de revertir.
    - Complejidad operativa.
    - Modulos no extraidos.

15. Diagramas Mermaid
    - Diagrama de arquitectura general.
    - Diagrama de comunicacion sincrona.
    - Diagrama de eventos.
    - Diagrama de resiliencia.
    - Diagrama de observabilidad.
    - Diagrama de secuencia end-to-end.

16. Evidencias tecnicas
    - Builds.
    - Tests.
    - Docker Compose.
    - TraceId y CorrelationId de prueba real.
    - Jaeger.
    - Prometheus.
    - Grafana.
    - RabbitMQ.
    - Queries SQL sugeridas.

17. Limitaciones conocidas
    - Seguridad de endpoint interno.
    - Migraciones productivas.
    - Gateway sin spans.
    - OpenTelemetry Collector pendiente.
    - `/metrics` sin proteccion.
    - Migracion historica no automatizada.
    - Modulos criticos no extraidos.

18. Conclusiones
    - Resume el valor de la evolucion.
    - Resalta que se priorizo bajo riesgo.
    - Explica por que la complejidad agregada es justificable para el reto.

19. Anexos tecnicos
    - Comandos Docker.
    - Comandos de build/test.
    - URLs de servicios.
    - Credenciales de desarrollo.
    - Eventos y colas.

## Datos reales que debes usar

Servicios:

- `modular-bank`
- `notifications-service`
- `audit-service`
- `gateway`
- `rabbitmq`
- `jaeger`
- `prometheus`
- `grafana`
- `gateway-metrics`

Puertos:

- Gateway: `8080`.
- ModularBank directo: `5235`.
- Notifications directo: `5236`.
- Audit directo: `5237`.
- RabbitMQ AMQP: `5672`.
- RabbitMQ Management: `15672`.
- RabbitMQ Prometheus: `15692`.
- Jaeger UI: `16686`.
- OTLP: `4317`, `4318`.
- Prometheus: `9090`.
- Grafana: `3000`.
- Nginx exporter: `9113`.

Broker:

- Exchange: `finbank.events`.
- Routing key: `notifications.created`.
- Queue: `audit.notification-created`.
- DLX: `finbank.events.dlx`.
- DLQ: `audit.notification-created.dlq`.
- DLQ routing key: `notifications.created.dead`.

Evento activo:

- `NotificationCreated`.
- Version `1.0`.
- Productor `notifications-service`.
- Consumidor `audit-service`.

Metricas custom:

- `finbank_broker_messages_published_total`.
- `finbank_broker_publish_failures_total`.
- `finbank_broker_messages_processed_total`.
- `finbank_broker_messages_duplicated_total`.
- `finbank_broker_consumer_retries_total`.
- `finbank_broker_messages_dlq_total`.

Evidencia de prueba real:

- TraceId: `93a555a7b56a21071abf883398625de1`.
- CorrelationId: `212fdbdc-f8ee-494a-9b88-b8eb1d997f3b`.
- NotificationId: `e73c31d3-fb12-4a65-94b4-5e363927172f`.
- Tests: `12` passed, `0` failed.

## Estilo de salida

Escribe en espanol profesional.

Usa Markdown.

Usa tablas cuando ayuden a comparar.

Incluye bloques Mermaid completos.

Se claro con lo que esta implementado y lo que queda pendiente.

No conviertas pendientes en funcionalidades terminadas.
