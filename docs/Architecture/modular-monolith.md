# Monolito modular

Buildy se despliega como **un solo proceso** (`Buildy.Api`), pero el código está dividido en módulos con fronteras que el compilador hace cumplir: un módulo no puede referenciar a otro. Así se puede extraer un módulo a su propio servicio más adelante sin reescribir sus reglas de negocio.

Módulos actuales: **AI, Billing, Identity y Sites** (`src/backend/Modules`). El resto de la hoja de ruta está en [overview.md](overview.md#futuro).

## Capas de un módulo

```mermaid
flowchart TB
    api["Buildy.Api<br/>endpoints y composición"]
    subgraph module["Módulo X"]
        infra["X.Infrastructure<br/>EF Core, Dapper, proveedores, DI"]
        app["X.Application<br/>casos de uso, contratos, DTOs"]
        domain["X.Domain<br/>entidades, reglas, eventos"]
    end
    subgraph bb["BuildingBlocks"]
        bbInfra["Infrastructure · Caching"]
        bbApp["Application"]
        bbDomain["Domain"]
        kernel["SharedKernel"]
    end

    api --> infra
    api --> app
    infra --> app --> domain
    infra --> bbInfra
    app --> bbApp
    domain --> kernel
    bbInfra --> bbApp --> bbDomain
    bbApp --> kernel
```

| Capa | Contiene | Puede referenciar |
|---|---|---|
| `Domain` | Entidades, agregados, enums, eventos de dominio, errores de dominio | `BuildingBlocks.SharedKernel` (y `BuildingBlocks.Domain` en Billing) |
| `Application` | Casos de uso (handlers o servicios), interfaces de puertos, DTOs, errores de aplicación | Su `Domain`, `BuildingBlocks.Application`, `.Domain` y `.SharedKernel` |
| `Infrastructure` | `DbContext`, repositorios, consultas Dapper, proveedores externos, `DependencyInjection.cs` | Su `Application` y `Domain`, `BuildingBlocks.Infrastructure` y `.Caching` |

Excepción: **AI no tiene `Domain`** ni persistencia propia; solo `Application` (contratos y `AiSiteDraftService`) e `Infrastructure` (proveedores y generador).

El estilo de los casos de uso varía por módulo:

- **Sites**: un handler por caso de uso (`ICommandHandler<TCommand, TResult>` / `IQueryHandler<TQuery, TResult>` de `BuildingBlocks.Application.CQRS`).
- **Identity, Billing y AI**: un servicio de aplicación por módulo (`IIdentityService`, `IBillingService`, `IAiSiteDraftService`).

Los dos estilos devuelven `Result` / `Result<T>` con un `Error` (código y mensaje) del `SharedKernel`; las excepciones quedan para fallos inesperados.

## Dependencias permitidas

1. **Ningún módulo referencia a otro.** Ni en `.csproj` ni en `using`. Solo `Buildy.Api` referencia a todos para componerlos.
2. **Un módulo habla con otro solo a través de un contrato de BuildingBlocks**, que implementa el módulo dueño y consume el resto:

   | Contrato (BuildingBlocks) | Lo implementa | Lo consumen |
   |---|---|---|
   | `IPlanLimitService` (cuotas del plan) | Billing (`PlanLimitService`) | Sites (sitios, páginas, dominios, almacenamiento, leads) y AI (generaciones al mes) |
   | `ICurrentTenant`, `ITenantContext`, `ITenantContextSetter` | BuildingBlocks (`BuildyTenantContext`, `HttpCurrentTenant`) | Todos |
   | `ICurrentUser`, permisos (`RequirePermission`) | BuildingBlocks (`HttpCurrentUser`, `PermissionAuthorizationHandler`) | Endpoints de todos los módulos |
   | `ICacheService` | BuildingBlocks.Caching (`HybridCacheService`) | Identity, Billing y Sites. Ver [../caching.md](../caching.md) |
   | `IAuditLogger` | BuildingBlocks (`LoggingAuditLogger`) | Identity, Billing, Sites y AI |
   | `IOutbox`, `INotificationSender` | BuildingBlocks (`EfOutbox<TContext>`, `LoggingNotificationSender`) | Sites |

   Si un módulo se registra sin el que implementa el contrato, debe tener un respaldo explícito. Ejemplo: Sites registra `UnlimitedPlanLimitFallback` con `TryAddScoped`, que solo aplica si Billing no registró antes `PlanLimitService` (en `Program.cs`, Billing va antes que Sites).
3. **Datos:** cada módulo es dueño de su esquema (`identity`, `billing`, `sites`) y nadie más lo lee ni lo escribe. No hay claves foráneas entre esquemas: un `TenantId` en Sites es un Guid, no una relación con `identity.Tenants`. Ver [../persistence.md](../persistence.md).
4. **AI → Sites pasa por el cliente:** AI devuelve una propuesta que **no se guarda** (`POST /api/ai/site-drafts`); el portal la envía, tras la aprobación del usuario, a Sites (`POST /api/sites/from-ai-proposal`). Sites valida la propuesta por su cuenta.

## Persistencia

- **Escritura:** EF Core, un `DbContext` por módulo. Billing y Sites heredan de `ModuleDbContext` (esquema, outbox, filtros de tenant y despacho de eventos). Identity hereda de `IdentityUserContext<BuildyUser, Guid>` de ASP.NET Identity, con los mismos filtros de tenant pero sin eventos ni outbox.
- **Lectura:** consultas Dapper donde conviene (`DapperSitesReadQueries` en Sites), con `IDbConnectionFactory`.
- **Constructores:** cada contexto recibe `DbContextOptions<SuContexto>` tipado. Con varios contextos registrados, el `DbContextOptions` sin tipo resuelve al último registrado (fallo A1); la prueba `Api.Tests/Persistence/ModuleDbContextRegistrationTests` lo vigila.

## Eventos y outbox

Hay dos tipos de evento:

| Tipo | Interfaz | Alcance | Ejemplos |
|---|---|---|---|
| Evento de dominio | `IDomainEvent` (SharedKernel) | Dentro del módulo, en la misma transacción | `SiteCreatedDomainEvent`, `SitePublishedDomainEvent`, `SiteUnpublishedDomainEvent`, `SiteDuplicatedDomainEvent`, `LeadCapturedDomainEvent` |
| Evento de integración | `IIntegrationEvent` (BuildingBlocks.Application) | Efecto externo, asíncrono, vía outbox | `LeadCapturedNotificationRequested` |

```mermaid
sequenceDiagram
    participant H as Handler (caso de uso)
    participant C as ModuleDbContext
    participant D as IDomainEventDispatcher
    participant O as IOutbox (EfOutbox)
    participant P as OutboxBackgroundService
    participant N as INotificationSender

    H->>C: SaveChangesAsync()
    C->>C: abre transacción y guarda el agregado
    C->>D: despacha los eventos de dominio
    D->>O: el handler encola un evento de integración
    C->>C: guarda el mensaje de outbox y hace commit
    Note over C: agregado y mensaje se guardan juntos, o ninguno
    loop en segundo plano
        P->>P: lee mensajes pendientes (lotes de 20)
        P->>N: IIntegrationEventHandler envía la notificación
        P->>P: Processed, o reintento con espera; DeadLetter al agotar intentos
    end
```

Reglas:

1. Los agregados acumulan eventos (`IHasDomainEvents`); `ModuleDbContext.SaveChangesAsync` los despacha **después** de guardar y **antes** del commit. Si un handler falla, se revierte todo.
2. Un handler de dominio no llama a servicios externos. Si hace falta un efecto externo (correo, webhook), encola un evento de integración con `IOutbox`.
3. Los handlers de integración deben ser idempotentes: un mensaje puede entregarse más de una vez. Sites guarda recibos en `sites.LeadNotifications` para no notificar dos veces.
4. Hoy solo Sites procesa su outbox (`OutboxBackgroundService<SitesDbContext>`). Billing tiene la tabla `billing.OutboxMessages` por heredar de `ModuleDbContext`, pero no publica eventos todavía.

El detalle del flujo de leads está en [../sites/api.md](../sites/api.md) ("Eventos de dominio y outbox").

## Cómo añadir un módulo

1. Crea `src/backend/Modules/<Nombre>/{Domain,Application,Infrastructure}` con las referencias de la tabla de capas.
2. Si tiene datos: un `DbContext` que herede de `ModuleDbContext`, con su `SchemaName`, constructor con opciones tipadas y migraciones propias.
3. Expón un `Add<Nombre>Infrastructure(IServiceCollection, IConfiguration)` y regístralo en `Program.cs`.
4. Añade sus endpoints en `src/backend/Api/Endpoints/<Nombre>/` con `RequirePermission` y, si es público, una política de rate limit.
5. Si necesita algo de otro módulo, define o reutiliza un contrato en `BuildingBlocks.Application`; no añadas una referencia entre módulos.
6. Documéntalo en `docs/modules/<nombre>.md` con la misma estructura que los existentes.
