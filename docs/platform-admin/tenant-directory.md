# Directorio global de tenants y suspensión (SA-03)

Operación y efectos del directorio del panel de superadmin. El contrato HTTP está en [api-contracts.md](api-contracts.md).

## Modelo

`identity.Tenants` gana cuatro columnas (migración `AddTenantStatus`):

- `Status`: `Active` o `Suspended`. Las filas existentes quedan en `Active`.
- `StatusChangedAt`, `StatusChangedByUserId` y `StatusReason`: el último cambio y quién lo hizo.

No se borra ni se oculta ningún dato al suspender. Reactivar devuelve el tenant a su estado normal.

La migración **no se aplica sola**: `dotnet ef database update --project src/backend/Modules/Identity/Infrastructure --context IdentityDbContext`, con `BUILDY_SQL_CONNECTION_STRING` (ver [../persistence.md](../persistence.md)).

## Efectos de suspender

| Superficie | Efecto | Dónde |
|---|---|---|
| Inicio de sesión | 403 `identity.tenant_suspended` si el tenant pedido está suspendido. Sin tenant pedido, entra al activo más antiguo; si no queda ninguno, 403 | `IdentityService.LoginAsync` |
| Refresh tokens | Se revocan todos los vigentes del tenant, en la misma transacción que el cambio de estado. Además, refresh rechaza cualquier token de un tenant suspendido | `PlatformTenantDirectory`, `IdentityService.RefreshAsync` |
| Access tokens ya emitidos | 401 en cualquier ruta: la validación del JWT consulta el estado del `tenant_id` | `AddAccessTokenStatusChecks` (Identity) |
| Sitios publicados | 404, igual que un sitio no publicado: páginas, `sitemap.xml` y `robots.txt` | `GetPublicPageHandler` |
| Medios públicos | 404 en cualquier host, incluido el origen del API | `GetPublicMediaHandler` |
| Formularios públicos | La captura de leads responde como sitio inexistente | `CapturePublicLeadHandler` |

**Al reactivar:**

- los miembros vuelven a iniciar sesión;
- los sitios y medios se sirven de nuevo;
- los refresh tokens revocados no vuelven: cada usuario inicia sesión otra vez.

### Retardo

El estado se lee con `ITenantStatusReader` (contrato en `BuildingBlocks.Application`, implementado por Identity). La caché es global y dura 30 s, con una clave por tenant (`identity:tenant-status:{id}`).

- **En el nodo que hace el cambio:** el efecto es inmediato, porque la entrada se borra al cambiar.
- **En los demás nodos:** el bus de invalidación de la caché la borra también. Si ese mensaje se pierde, el retardo máximo es de 30 s.
- **En el edge (Front Door):** el 404 sale con `no-store`, pero una página cacheada **antes** de la suspensión puede seguir sirviéndose hasta `Sites:PublicCacheSeconds`.

### Qué no cambia

- Los datos del tenant y sus suscripciones. Billing no se toca: la facturación de un tenant suspendido la decide el Agente C (SA-06).
- Las cuentas de los usuarios. Un usuario de varios tenants sigue entrando en los que estén activos.
- El directorio y el panel de superadmin, que siguen mostrando el tenant.

## Auditoría

Cada intento de suspender o reactivar, con éxito o no, se registra con `IAuditLogger`:

- **Acción:** `platform.tenant.suspended` o `platform.tenant.reactivated`.
- **Recurso:** `Tenant` y su id.
- **Metadata** (solo claves del allowlist):
  - `outcome`;
  - `reason`: el motivo del operador si hubo éxito, el código de error si falló;
  - `source=platform-admin`;
  - `status`: el estado nuevo y los refresh tokens revocados.

No se registran correos ni otros datos personales.

**Pendiente de SA-08 (Agente A):** el actor y el correlation id en la propia entrada. Hoy el actor queda en `Tenants.StatusChangedByUserId`, y el log lleva el trace de la petición.

## Aislamiento

- Las lecturas entre tenants viven solo en `PlatformTenantDirectory`, con `IgnoreQueryFilters()` explícito sobre las membresías. No se desactiva ningún filtro global.
- Las escrituras usan un `IdentityDbContext` fijado al tenant objetivo. Así la validación de escrituras tenant-scoped sigue activa y el request no recibe ningún tenant.
- Las rutas ordinarias de tenant no cambian. Ninguna permite enumerar ni consultar otros tenants: lo cubren las pruebas `Api.Tests/PlatformAdmin`.

## Pruebas

- `Identity.Persistence.Tests/PlatformTenantDirectoryTests` (5):
  - búsqueda, filtros, orden y paginación;
  - detalle;
  - motivo obligatorio y auditoría de fallos;
  - efectos en login y refresh, solo sobre el tenant afectado;
  - invalidación de la caché de estado y reactivación;
  - usuario con tenants activos y suspendidos.
- `Api.Tests/PlatformAdmin/PlatformTenantEndpointsTests` (12):
  - 401 sin token;
  - 403 para los cuatro roles de tenant en las cuatro rutas;
  - claims con otro nombre o valor rechazados;
  - permisos de lectura y de estado separados;
  - errores HTTP;
  - access token de un tenant suspendido rechazado al instante.
- `Sites.Persistence.Tests`:
  - página, sitemap y robots en 404 mientras dura la suspensión (`SitesPublishingTests`);
  - medios y leads (`SitesT10EngagementTests`).
