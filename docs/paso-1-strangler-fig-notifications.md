# Paso 1 - Strangler Fig para Notifications

## Modulo seleccionado

El modulo seleccionado para la primera extraccion es `notifications`.

## Justificacion

Se selecciona el modulo notifications como primera extraccion porque tiene bajo riesgo transaccional frente a modulos criticos como accounts o transfers. Su responsabilidad esta orientada al envio de alertas al cliente ante eventos de negocio, por lo que puede evolucionar como servicio autonomo sin afectar directamente la consistencia fuerte de saldos bancarios.

## Arquitectura aplicada

Se aplico Strangler Fig creando un microservicio independiente llamado `notifications-service` y agregando un gateway/reverse proxy que enruta el trafico de notifications hacia el nuevo servicio.

El monolito remanente conserva el modulo original `Modules/Notifications` para permitir rollback y ejecucion local. La escritura desde el monolito puede operar en modo local o remoto mediante configuracion:

- `Notifications:Mode=Local`: usa la implementacion local del monolito.
- `Notifications:Mode=Remote`: usa `HttpNotificationsService` para llamar al microservicio.

## Clean Architecture

El microservicio separa responsabilidades en capas:

- `Domain`: contiene la entidad `Notification` y el enum `NotificationType`. No depende de ninguna otra capa.
- `Application`: contiene comandos, queries, handlers, DTOs y puertos.
- `Infrastructure`: implementa persistencia con EF Core y el puerto `INotificationRepository`.
- `Api`: expone endpoints HTTP y delega a handlers.

## Arquitectura Hexagonal

La arquitectura hexagonal se aplico definiendo el puerto `INotificationRepository` en Application. Infrastructure implementa ese puerto con `EfNotificationRepository`.

Los casos de uso no conocen EF Core ni PostgreSQL. Los endpoints HTTP tampoco acceden directamente a la base de datos; solo construyen comandos o queries y los delegan a handlers.

## CQRS

Se separaron operaciones de escritura y lectura:

- Escritura: `CreateNotificationCommand` y `CreateNotificationCommandHandler`.
- Lectura: `GetNotificationsQuery` y `GetNotificationsQueryHandler`.

El endpoint interno `POST /internal/notifications` ejecuta el comando de escritura. El endpoint publico `GET /notifications` ejecuta la query de lectura.

## Contrato HTTP

El contrato publico actual se mantiene:

```http
GET /notifications
Authorization: Bearer <jwt>
```

Comportamiento:

- JWT Bearer obligatorio.
- El `userId` se obtiene desde el claim `sub` o `NameIdentifier`.
- Responde solo las notificaciones del usuario autenticado.
- Ordena por `CreatedAt DESC`.

Endpoint interno agregado:

```http
POST /internal/notifications
Content-Type: application/json

{
  "userId": "00000000-0000-0000-0000-000000000000",
  "type": "TransferSent",
  "payload": {
    "amount": "75.00"
  }
}
```

Este endpoint es usado por el monolito remanente cuando `Notifications:Mode=Remote`.

## Base de datos exclusiva

El microservicio usa una base de datos PostgreSQL exclusiva:

- Servicio Docker: `notifications-postgres`
- Base de datos: `notifications_service`
- Schema: `notifications`
- Tabla: `notifications.notifications`

El monolito conserva su base `modular_bank`.

## Archivos creados

- `notifications-service/NotificationsService.csproj`
- `notifications-service/Program.cs`
- `notifications-service/appsettings.json`
- `notifications-service/appsettings.Development.json`
- `notifications-service/Dockerfile`
- `notifications-service/Domain/Notification.cs`
- `notifications-service/Domain/NotificationType.cs`
- `notifications-service/Application/Commands/CreateNotificationCommand.cs`
- `notifications-service/Application/Queries/GetNotificationsQuery.cs`
- `notifications-service/Application/Handlers/CreateNotificationCommandHandler.cs`
- `notifications-service/Application/Handlers/GetNotificationsQueryHandler.cs`
- `notifications-service/Application/DTOs/CreateNotificationRequest.cs`
- `notifications-service/Application/DTOs/NotificationDto.cs`
- `notifications-service/Application/Ports/INotificationRepository.cs`
- `notifications-service/Infrastructure/Persistence/NotificationsDbContext.cs`
- `notifications-service/Infrastructure/Repositories/EfNotificationRepository.cs`
- `notifications-service/Infrastructure/External/.gitkeep`
- `notifications-service/Api/NotificationsEndpoints.cs`
- `gateway/nginx.conf`
- `src/ModularBank/Dockerfile`
- `src/ModularBank/Modules/Notifications/Infrastructure/HttpNotificationsService.cs`
- `docs/paso-1-strangler-fig-notifications.md`

## Archivos modificados

- `docker-compose.yml`
- `src/ModularBank/Program.cs`
- `src/ModularBank/appsettings.json`
- `src/ModularBank/appsettings.Development.json`
- `src/ModularBank/Modules/Notifications/Infrastructure/NotificationsModuleExtensions.cs`
- `src/ModularBank/ModularBank.csproj`

## Paso a paso realizado

1. Se analizo la estructura del monolito modular.
2. Se identifico el modulo `notifications` y su contrato HTTP actual.
3. Se creo `notifications-service` como microservicio independiente.
4. Se copio el modelo conceptual de notifications hacia Domain sin dependencias externas.
5. Se agregaron comandos, queries y handlers en Application.
6. Se definio el puerto `INotificationRepository`.
7. Se implemento el repositorio EF Core en Infrastructure.
8. Se expusieron endpoints HTTP en Api, delegando a handlers.
9. Se agrego compatibilidad JWT con el mismo secreto del monolito.
10. Se agrego una base PostgreSQL exclusiva para notifications.
11. Se agrego `HttpNotificationsService` en el monolito para escritura remota configurable.
12. Se actualizo Docker Compose para levantar monolito, microservicio, base exclusiva y gateway.
13. Se agrego Nginx como reverse proxy para enrutar `/notifications` y `/api/notifications`.

## Estrategia de migracion de datos sin downtime

1. Desplegar `notifications-service` con su base exclusiva vacia.
2. Mantener el modulo original en el monolito como fuente estable.
3. Activar escritura dual temporal o `Notifications:Mode=Remote` para enviar nuevas notificaciones al microservicio.
4. Migrar historico desde `modular_bank.notifications.notifications` hacia `notifications_service.notifications.notifications`.
5. Validar conteos por usuario y muestras de payloads.
6. Cambiar el gateway para que lecturas `/notifications` apunten al microservicio.
7. Mantener rollback posible cambiando el gateway hacia el monolito y `Notifications:Mode=Local`.
8. Retirar el modulo original en una fase posterior, cuando no existan lecturas/escrituras dependientes del monolito.

## Como levantar el proyecto

Desde la raiz del repo:

```powershell
docker compose up --build
```

Servicios principales:

- Gateway: `http://localhost:8080`
- Monolito remanente: servicio interno `modular-bank:8080`
- Notifications service: servicio interno `notifications-service:8080`
- PostgreSQL monolito: `localhost:5433`
- PostgreSQL notifications: `localhost:5434`

## Como probar el endpoint

1. Registrar o iniciar sesion a traves del gateway:

```powershell
$auth = Invoke-RestMethod -Method Post `
  -Uri http://localhost:8080/auth/register `
  -ContentType 'application/json' `
  -Body (@{
    email = "demo-notifications@example.com"
    password = "Password123!"
    name = "Demo Notifications"
  } | ConvertTo-Json)
```

2. Consultar notifications por el contrato original:

```powershell
Invoke-RestMethod `
  -Uri http://localhost:8080/notifications `
  -Headers @{ Authorization = "Bearer $($auth.accessToken)" }
```

3. Tambien se puede probar por la ruta versionada del gateway:

```powershell
Invoke-RestMethod `
  -Uri http://localhost:8080/api/notifications `
  -Headers @{ Authorization = "Bearer $($auth.accessToken)" }
```

## Diagrama Mermaid

```mermaid
graph TD
    Client([Cliente HTTP])
    Gateway[Nginx Gateway]

    Client --> Gateway
    Gateway -->|/notifications, /api/notifications| NotificationsApi[notifications-service Api]
    Gateway -->|resto del trafico| Monolith[Monolito remanente]

    subgraph Monolito remanente
        Auth[Auth]
        Accounts[Accounts]
        Transfers[Transfers]
        NotificationsLocal[Notifications local fallback]
        Audit[Audit]
        HttpNotifications[HttpNotificationsService]
    end

    subgraph notifications-service
        Api[Api Endpoints]
        Commands[Application Commands]
        Queries[Application Queries]
        Handlers[Application Handlers]
        Ports[Application Ports]
        Domain[Domain]
        Repo[Infrastructure Repository]
        DbContext[Infrastructure Persistence]
    end

    Monolith --> MonolithDb[(PostgreSQL modular_bank)]
    Transfers --> HttpNotifications
    HttpNotifications -->|POST /internal/notifications| NotificationsApi

    NotificationsApi --> Api
    Api --> Commands
    Api --> Queries
    Commands --> Handlers
    Queries --> Handlers
    Handlers --> Ports
    Handlers --> Domain
    Repo -.implements.-> Ports
    Repo --> DbContext
    DbContext --> NotificationsDb[(PostgreSQL notifications_service)]
```
