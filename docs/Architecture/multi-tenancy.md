# Multi-tenencia

Buildy usa **una base de datos compartida**: todas las filas de un tenant llevan su `TenantId`, y el aislamiento lo aplica el código en cada capa. Un tenant es la cuenta de un cliente (`identity.Tenants`); un usuario puede pertenecer a varios con un rol en cada uno.

Este documento resume el modelo. Los roles y permisos están en [../security/roles.md](../security/roles.md), y las reglas de persistencia (Dapper, índices únicos) en [../persistence.md](../persistence.md).

## De dónde sale el tenant

```mermaid
flowchart LR
    login["POST /api/auth/login<br/>(tenantId opcional)"] --> membership["Membresía activa<br/>TenantMembership"]
    membership --> jwt["JWT con claim tenant_id<br/>y el rol de ese tenant"]
    jwt --> ctx["BuildyTenantContext<br/>(ITenantContext)"]
    host["Host del sitio público<br/>o websiteId del formulario"] --> setter["ITenantContextSetter.Set(...)"]
    setter --> ctx
    ctx --> current["HttpCurrentTenant<br/>(ICurrentTenant)"]
    current --> efq["Filtros de EF Core"]
    current --> cache["Prefijo de caché"]
    current --> limits["Cuotas del plan"]
```

1. **Usuario autenticado:** al iniciar sesión, Identity elige una membresía activa (la pedida en `tenantId` o, si no se pide, la más antigua) y emite un JWT con el claim `tenant_id` (`TenantClaimTypes.TenantId`) y el rol de **ese** tenant. Cambiar de tenant es pedir otro token.
2. **Petición anónima con dueño conocido** (captura de un lead desde un sitio publicado): el caso de uso resuelve el tenant del sitio y lo fija con `ITenantContextSetter.Set(tenantId)`. Ejemplo: `CapturePublicLeadHandler`.
3. `BuildyTenantContext` (scoped por request) lee primero el valor fijado y, si no hay, el claim. `Set` **falla** si el id está vacío, si contradice el claim del usuario autenticado o si ya se había fijado otro tenant en el mismo request.
4. `HttpCurrentTenant` expone `ICurrentTenant.TenantId`: `null` mientras no haya tenant resuelto.

## Dónde se aplica el aislamiento

| Capa | Mecanismo | Si no hay tenant |
|---|---|---|
| Endpoints | `RequireAuthorization` + `RequirePermission(...)`; los permisos salen del rol del tenant del token | 401 / 403 |
| Casos de uso | Comprueban `ICurrentTenant.TenantId` al empezar y devuelven `TenantRequired` | Error `Sites.TenantRequired` / `identity.tenant_required` |
| Lectura con EF Core | `TenantPersistenceConventions.ApplyQueryFilters`: filtro global `TenantId == CurrentTenantId` en toda entidad `ITenantOwned` | La consulta no devuelve nada (falla cerrada) |
| Escritura con EF Core | `TenantPersistenceConventions.ValidateWrites` en `SaveChanges`: al insertar asigna el tenant si falta; rechaza escribir o cambiar filas de otro tenant | `InvalidOperationException` |
| Lectura con Dapper | La consulta incluye `TenantId` como parámetro desde `ICurrentTenant` (Dapper no aplica filtros) | Regla de código, revisada en pruebas |
| Caché | `CacheScope.Tenant` antepone `t:{tenantId}` a claves y tags; sin tenant, lanza excepción. Ver [../caching.md](../caching.md) | Excepción, nunca una entrada compartida |
| Cuotas | `PlanLimitService` (Billing) exige tenant resuelto y filtra el uso por tenant | `InvalidOperationException` |
| Medios | Ruta del blob `{tenantId:N}/{websiteId o "library"}/{archivo}` | — |

Entidades con `ITenantOwned` hoy:

- **Identity:** `TenantMembership`, `RefreshToken`;
- **Billing:** `Subscription`, `BillingPayment`, `BillingUsage`;
- **Sites:** `Website`, `Page`, `Section`, `Component`, `Lead`, `MediaFile`.

Son **globales** a propósito: `BillingPlan` (catálogo de planes), `Template` (plantillas de Sites), `PlatformFeatureFlag` (`platform.FeatureFlags`) y el propio `Tenant`.

## Rutas públicas

El sitio publicado y sus recursos se sirven a visitantes anónimos, sin tenant en el token. Esas lecturas usan `IgnoreQueryFilters()` y se limitan a lo que ya es público por diseño:

- resolver el host a un sitio publicado (subdominio o dominio propio verificado);
- leer el snapshot publicado de ese sitio;
- leer un medio asociado a un sitio (`GET /api/sites/public/media/{id}`, `GetPublicMediaHandler`).

Las entradas de caché de estas rutas son globales y van por ids únicos entre tenants (`sites:host:*`, `sites:published:*`). El snapshot cacheado guarda también el tenant dueño del sitio.

**Medios entre tenants** (corrección B2-1):

- **Al guardar**, las secciones, el SEO de página, el SEO y los ajustes del sitio, y las propuestas de Laby AI solo pueden referenciar medios del propio tenant (`MediaReferences`). Si no, la operación falla con `Sites.InvalidMediaReference`.
- **Al servir**, si la petición llega al host de un sitio, el medio solo se entrega si es del tenant de ese sitio publicado. Desde cualquier otro host, como el origen del API que usa la vista previa del editor, se sirve igual que antes.

## Pruebas de aislamiento

- `tests/Buildy.TestingSupport/MultiTenancy/TenantIsolationTestBase.cs`: base compartida para sembrar y leer desde contextos de tenants distintos.
- Por módulo: `Identity.Persistence.Tests`, `Billing.Persistence.Tests` y `Sites.Persistence.Tests` (`SitesTenantIsolationTests`, `SitesT10EngagementTests` y las pruebas de caché `SitesCacheTests`).
- `BuildingBlocks.Tests/Caching`: un tenant no lee ni invalida entradas de otro.

## Reglas para código nuevo

1. Toda entidad de un tenant implementa `ITenantOwned`; los índices únicos incluyen `TenantId`.
2. Ningún caso de uso confía en un `tenantId` que venga del cliente: usa `ICurrentTenant`. La única excepción son los flujos públicos, que resuelven el tenant desde un recurso publicado y lo fijan con `ITenantContextSetter`.
3. `IgnoreQueryFilters()` solo en lecturas públicas o de plataforma, justificado en un comentario, y nunca para escribir.
4. Las consultas Dapper incluyen `TenantId` siempre.
5. Cada nueva ruta con datos de tenant lleva una prueba de que otro tenant no puede leerla ni modificarla.
