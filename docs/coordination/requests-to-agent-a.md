# Solicitudes del Agente C para el Agente A

## Tarea 13: Laby AI conectada en el host de la API (hecho por C, 2026-12-05)

A pedido del usuario, el Agente C cerró la Tarea 13 y editó `src/backend/Api/Program.cs`:

- `builder.Services.AddAiInfrastructure(builder.Configuration);`, después de Sites.
- `app.MapAiEndpoints();`, después de `MapSitesEndpoints()`.
- Los `using` de `Buildy.Modules.AI.Infrastructure` y `Buildy.Api.Endpoints.Ai`.

Se comprobó que la API arranca en Development, con la validación de dependencias activa, y que
`/api/ai/site-drafts`, `/api/ai/usage` y `/api/sites/from-ai-proposal` aparecen en OpenAPI
y piden autenticación.

El proveedor local por defecto es `Ai:Provider=fake`. Otros proveedores se registran con
`AddAiProvider<TProvider>("clave")`.

## Tarea 14: caché HybridCache y feature flag persistido de Redis

La integración de caché y el feature flag persistido quedó integrada en `dev`:

- **API:** `Program.cs` registra `AddBuildyCaching` una sola vez. Redis puede actuar como L2
  cuando existe `ConnectionStrings:redis` y `RedisCacheEnabled` está habilitado; de lo contrario,
  se usa solo L1.
- **Persistencia:** Identity administra `platform.FeatureFlags`. La migración crea
  `RedisCacheEnabled` con valor inicial `false`; el proveedor singleton mantiene el estado en
  memoria y lo refresca desde la base de datos cada 30 segundos. Ejecuta las migraciones de
  Identity antes de iniciar la API.
- **Invalidación:** las operaciones Redis L2 y el listener Pub/Sub permanecen inactivos mientras
  el flag está apagado. El cambio del flag se aplica sin reiniciar la API.
- **Billing:** el catálogo de planes y sus límites se cachean globalmente con tag `billing:plans`.
  La suscripción y el uso del tenant siguen leyéndose de la base de datos.
- **Identity:** las asignaciones tenant/rol se cachean con claves tenant-scoped y se invalidan al
  cambiar el rol. El mapa estático `RolePermissionMap` no se cachea.

La estrategia y convenciones para Sites están documentadas en [`caching.md`](../caching.md).

## SA-03: directorio de tenants (Agente B, 2026-12-07)

Rama `agent-b/sa-03-platform-admin-tenant-directory-search-and-suspension`. SA-01 y SA-02 aún no estaban en `dev`, así que B dejó una frontera **provisional que falla cerrada**. Pedidos para A:

1. **Sustituir la política provisional.** `Api/Endpoints/PlatformAdmin/PlatformAdminAuthorization.cs` exige el claim `platform_permission` con el permiso exacto, y nada lo emite hoy. Al cerrar SA-02, reemplaza `Require` por tus políticas. Los permisos usados son los de tu matriz de SA-01: `platform.tenants.read` y `platform.tenants.status.write`. Ojo: el provisional comprueba el permiso directamente en el claim `platform_permission`; tu diseño de SA-02 deriva los permisos de los claims `platform_role`, así que solo hay que cambiar `Require`, no las rutas. El contrato está en `docs/platform-admin/api-contracts.md`.
2. **Auditoría (SA-08).** Las acciones `platform.tenant.suspended` y `platform.tenant.reactivated` usan `IAuditLogger` con claves del allowlist (`outcome`, `reason`, `source`, `status`). Faltan el **actor** y el **correlation id** en la entrada. Hoy el actor queda en `Tenants.StatusChangedByUserId`. Cuando publiques el contrato de SA-08, B migra estas dos acciones.
3. **Archivos de tu zona que B tocó (mínimo):**
   - `Api/Program.cs`: `app.MapPlatformTenantEndpoints();` y su `using`.
   - Validación del JWT: `AddAccessTokenStatusChecks` (en `Identity/Infrastructure/DependencyInjection.cs`) encadena un `OnTokenValidated` que rechaza (401) los tokens cuyo `tenant_id` está suspendido. Conserva cualquier handler previo. Si SA-02 define sus propios eventos JWT, mantén esta comprobación.
4. **Nuevo contrato en `BuildingBlocks.Application/Contracts`:** `ITenantStatusReader`, que usan Sites y la validación del JWT.

## SA-04: usuarios y membresías (Agente B, 2026-12-07)

Rama `agent-b/sa-04-platform-admin-user-search-account-lock-and-session-revocation`, apilada sobre SA-03. Usa tus permisos `platform.users.read` y `platform.users.support` con la misma política provisional.

1. **Desactivar o activar una membresía.** La matriz de SA-01 no la lista. B la puso bajo `platform.users.support`, por ser una acción de soporte de acceso más acotada que bloquear la cuenta entera. No cambia el rol: eso queda en `platform.memberships.roles.write` (SA-05). **Confirma o reasigna.**
2. **Validación del JWT.** `AddSuspendedTenantTokenRejection` pasa a llamarse `AddAccessTokenStatusChecks`. Ahora rechaza también, con 401:
   - los tokens de una cuenta bloqueada por la plataforma;
   - los de una membresía inactiva;
   - los emitidos (`nbf`) antes de `SessionsRevokedAt`.

   **Se aplica también a tus tokens de plataforma** (sin `tenant_id`): bloquear la cuenta de un operador o revocar sus sesiones también lo saca del panel. Si tus tokens no traen `nbf`, cuentan como anteriores a cualquier revocación.
3. **SA-08.** Nuevas acciones para tu contrato de auditoría: `platform.user.viewed` (lectura del detalle con el email completo), `platform.user.locked`, `.unlocked`, `.sessions_revoked`, `.access_email_sent`, `platform.membership.deactivated` y `.activated`.
4. **Controles de la matriz.** "Lock/unlock … revoke sessions" exige motivo y cuenta explícita: implementado. El panel nunca ve ni fija contraseñas; el correo de acceso reutiliza la recuperación de contraseña.

## SA-05: roles de membresía (Agente B, 2026-12-07)

Rama `agent-b/sa-05-platform-admin-membership-role-assignment-and-effective-permissions`, apilada sobre SA-04. Usa tus permisos `platform.memberships.read` y `platform.memberships.roles.write` con la misma política provisional.

1. **Validación del JWT.** `AddAccessTokenStatusChecks` compara ahora el claim `role` de un token **con `tenant_id`** con el rol actual de la membresía, y responde 401 (`identity.role_changed`) si no coinciden; el refresh emite el rol nuevo. Los tokens de plataforma (sin `tenant_id`) no se comparan. Si SA-02 añade claims de rol a los tokens de plataforma, usa `platform_role` (no `role`) para no mezclarlos. **Confirma.**
2. **SA-08.** Nueva acción `platform.membership.role_changed` (metadata `status` = `Editor->Admin`).
3. **Matriz de SA-01.** Ningún rol de tenant da permisos `platform.*` (hay una prueba). Los roles personalizados quedan fuera; su diseño está en `docs/platform-admin/membership-roles.md` y pediría un permiso de plataforma propio en tu matriz.
## Panel de Superadmin — SA-06 (Agente C, 2026-12-07)

Rama `agent-c/sa-06-platform-admin-subscriptions-and-manual-payments`. Contrato completo en
`docs/platform-admin/billing.md`. C necesita de A:

1. **Permisos de plataforma (SA-01/SA-02).** Las rutas `/api/platform-admin/billing/*` exigen
   `platform.billing.read` (lecturas) y `platform.billing.manage` (acciones), con
   `.RequirePermission(...)`. Las constantes viven por ahora en
   `Api/Endpoints/PlatformAdmin/PlatformBillingEndpoints.cs` (`PlatformBillingPermissions`).
   Ningún rol de tenant las concede, así que hoy todas las llamadas devuelven 403.
   - Se propone: `platform.superadmin` → read + manage; `platform.billing` → read + manage;
     `platform.support` → read.
   - Si la matriz usa otros nombres, o un mecanismo distinto de `RequirePermission`, se cambian
     esos dos valores y la prueba `Api.Tests/PlatformAdmin/PlatformBillingEndpointMetadataTests`.
   - C no tocó `Permissions`, `RolePermissionMap` ni las políticas.
2. **Identidad del operador.** El actor se toma de `ICurrentUser.UserId`. Hace falta que una
   sesión de plataforma tenga ese id y que no dependa de un `tenant_id`. Las acciones no usan
   el tenant de la sesión: el destino va en la ruta.
3. **Auditoría (SA-08).** Cada acción emite `IAuditLogger` con la acción
   `billing.admin.*` y metadata `source`, `targetTenantId`, `actorUserId`, `permission`,
   `reason`, `correlationId`, `outcome` y `errorCode`. `LoggingAuditLogger` descarta todas las
   que no están en su allowlist (`targetTenantId`, `actorUserId`, `permission`, `correlationId`,
   `errorCode`) y registra el tenant de la sesión, no el objetivo. Cuando exista el contrato de
   auditoría global, C adapta `BillingAdminService.AuditAsync`/`AdminAuditLogger`.
4. **Doble control.** Si la matriz exige doble control para confirmar pagos, hay que definir el
   flujo (solicitud + aprobación por otro operador); hoy es una sola persona con motivo.
5. **`Program.cs`.** C añadió `app.MapPlatformBillingEndpoints();` (después de `MapBillingEndpoints()`) y su `using Buildy.Api.Endpoints.PlatformAdmin;`. No hay otros cambios en el host.
6. **Resuelto (2026-12-07).** SA-06 usa ya los nombres aprobados: `platform.billing.read`, `platform.billing.subscriptions.write` (cambio de plan y cancelación) y `platform.billing.payments.confirm` (confirmar/rechazar). Ya no existe `platform.billing.manage`. Los valores están en `PlatformBillingPermissions` para no depender de la rama de A; al integrar SA-02 se cambian por `PlatformPermissions`.

## Panel de Superadmin — SA-07 (Agente C, 2026-12-07)

Rama `agent-c/sa-07-platform-usage-dashboard-and-quota-alerts` (sobre SA-06). Contrato en `docs/platform-admin/usage.md`.

1. **Permiso.** `GET /api/platform-admin/usage/overview` y `/tenants` exigen `platform.usage.read` con `.RequirePermission(...)`. Es el mismo valor que `PlatformPermissions.UsageRead`; la constante vive por ahora en `PlatformUsagePermissions` (`Api/Endpoints/PlatformAdmin/PlatformUsageEndpoints.cs`). Al integrar SA-02 se cambia por la tuya.
2. **`Program.cs`.** C añadió `app.MapPlatformUsageEndpoints();` junto a `MapPlatformBillingEndpoints()`. No hay otros cambios en el host.
3. **Auditoría (SA-08).** Las dos rutas devuelven solo IDs de tenant, códigos de plan y cifras, así que no se auditan. Si la matriz decide auditar las vistas agregadas, dilo y C añade la llamada.

## Panel de Superadmin — SA-09 (Agente C, 2026-12-07)

Rama `agent-c/sa-09-platform-admin-shell-login-and-directory-pages`. Detalle en `docs/platform-admin/panel.md`.

1. **Login y token.** El portal usa `POST /api/platform/auth/login` y lee `accessToken`, `accessTokenExpiresAt`, `userId` y `roles`. El token se guarda solo en memoria y se envía únicamente a `/api/platform/*` y `/api/platform-admin/*`; el token del tenant ya no se envía a esas rutas. Si cambia la forma de la respuesta, avisa.
2. **Permisos en el portal.** El portal deriva los permisos de `roles` con una copia de `PlatformRolePermissionMap` (`features/platform-admin/core/platform-permissions.ts`), solo para mostrar u ocultar. Si publicas un endpoint con los permisos efectivos del operador (por ejemplo `GET /api/platform/me`), C cambia la copia por esa llamada.
3. **Auditoría.** La sección Auditoría usa `GET /api/platform/audit`, `/support` y `/billing` con `page` y `pageSize` (50). No hay filtros: si los añades (acción, tenant, fechas), C los conecta.
4. **SA-06/07 con `IPlatformAuditLogger`.** Pendiente: el contrato está en tu rama, no en `dev`. C adapta `BillingAdminService` en cuanto SA-08 se integre, para no depender de una rama sin integrar.
5. **Portal del tenant.** C tocó `core/interceptors/auth.interceptor.ts` (no envía el token del tenant a rutas de plataforma), `error.interceptor.ts` (sin toast para `identity.tenant_suspended`) y `app.config.ts` (registra `platformAuthInterceptor`).
