# Módulo Identity

**Responsabilidad:** cuentas de usuario, tenants y membresías con rol, autenticación con JWT y refresh tokens, recuperación de contraseña y el feature flag de plataforma que habilita Redis.

- Código: `src/backend/Modules/Identity/{Domain,Application,Infrastructure}`.
- Endpoints: `src/backend/Api/Endpoints/Identity/IdentityEndpoints.cs`.
- Esquema: `identity` (más `platform.FeatureFlags`).
- Contratos y flujo de autenticación: [../api/auth-flow.md](../api/auth-flow.md). Roles y permisos: [../security/roles.md](../security/roles.md).

## Entidades

| Entidad | Capa | Descripción |
|---|---|---|
| `BuildyUser` | Infrastructure (`Identity/BuildyUser.cs`) | Usuario de ASP.NET Identity con `DisplayName` y `CreatedAt`. Email único. `LockedByPlatformAt` y `SessionsRevokedAt` para el bloqueo y la revocación de sesiones del panel (SA-04). |
| `Tenant` | Domain | Cuenta de un cliente. Global (no es `ITenantOwned`). `Status` (`Active` o `Suspended`) con el motivo, el operador y la fecha del último cambio (SA-03). |
| `TenantMembership` | Domain | Usuario ↔ tenant con un `TenantRole` y `IsActive`. Única por (tenant, usuario). |
| `TenantRole` | Domain (enum) | `Owner`, `Admin`, `Editor`, `Viewer`. |
| `RefreshToken` | Domain | Hash del token, tenant, usuario, caducidad y sello de seguridad del usuario. |
| `PlatformFeatureFlag` | Infrastructure | Flags globales en `platform.FeatureFlags`; hoy solo `RedisCacheEnabled` (sembrado en `false`). |

`IdentityDbContext` hereda de `IdentityUserContext<BuildyUser, Guid>` (no de `ModuleDbContext`): aplica los mismos filtros y validaciones de tenant, pero no despacha eventos ni tiene outbox.

## Casos de uso

Todos en `IIdentityService` (`Application/Authentication/IdentityContracts.cs`), implementado por `IdentityService`:

| Método | Qué hace |
|---|---|
| `RegisterAsync` | Crea el usuario, su primer tenant y la membresía `Owner`; devuelve la sesión. |
| `LoginAsync` | Valida credenciales (con bloqueo), elige la membresía activa pedida o la más antigua y emite JWT + refresh token. |
| `RefreshAsync` | Rota el refresh token y emite un JWT nuevo para el mismo tenant. |
| `RevokeRefreshTokenAsync` | Cierra la sesión revocando el refresh token. |
| `RequestPasswordResetAsync` / `ResetPasswordAsync` | Recuperación con token de un solo uso, enviado por `IIdentityEmailSender` (`SmtpIdentityEmailSender`). |
| `GetProfileAsync` / `UpdateProfileAsync` | Perfil del usuario actual. |
| `GetTenantUserAsync` | Perfil de un miembro del tenant actual. |
| `ChangeTenantRoleAsync` | Cambia el rol de un miembro; solo un Owner asigna o quita Owner y siempre queda al menos uno. |

Otros servicios del módulo:

- `JwtTokenService` (`IJwtTokenService`) firma los tokens con el claim `tenant_id` y el rol (`JwtOptions`).
- `IdentityService` cachea la asignación tenant/rol (`CachedTenantRoleAssignment`) en `identity:roles:{userId}` durante un minuto y la invalida con el tag `identity:roles` al cambiar un rol ([../caching.md](../caching.md)).
- `DatabaseRedisCacheFeatureFlagRefreshService` (hosted service) relee `RedisCacheEnabled` cada 30 segundos.

## Eventos

Ninguno. Identity no publica eventos de dominio ni de integración.

## Endpoints

| Método y ruta | Acceso | Nombre |
|---|---|---|
| `POST /api/auth/register` | Público, política `identity-register` | `Register` |
| `POST /api/auth/login` | Público, política `identity-login` | `Login` |
| `POST /api/auth/refresh` | Refresh token | `RefreshAccessToken` |
| `POST /api/auth/logout` | Refresh token | `Logout` |
| `POST /api/auth/forgot-password` | Público, política `identity-password-reset` | `RequestPasswordReset` |
| `POST /api/auth/reset-password` | Público, política `identity-password-reset` | `ResetPassword` |
| `GET /api/users/me` | JWT | `GetMyProfile` |
| `PUT /api/users/me` | JWT | `UpdateMyProfile` |
| `GET /api/users/{userId}` | `users.manage` | `GetTenantUser` |
| `GET /api/users/roles` | `users.manage` | `GetTenantRoles` |
| `PUT /api/users/{userId}/role` | `users.manage` | `ChangeTenantUserRole` |
| `GET /api/platform/tenants` | Permiso de plataforma `platform.tenants.read` | `SearchPlatformTenants` |
| `GET /api/platform/tenants/{tenantId}` | `platform.tenants.read` | `GetPlatformTenant` |
| `POST /api/platform/tenants/{tenantId}/suspend` | `platform.tenants.status.write` | `SuspendPlatformTenant` |
| `POST /api/platform/tenants/{tenantId}/reactivate` | `platform.tenants.status.write` | `ReactivatePlatformTenant` |
| `GET /api/platform/users` | `platform.users.read` | `SearchPlatformUsers` |
| `GET /api/platform/users/{userId}` | `platform.users.read` | `GetPlatformUser` |
| `POST /api/platform/users/{userId}/lock`, `/unlock`, `/sessions/revoke`, `/access-email` | `platform.users.support` | `LockPlatformUser`, `UnlockPlatformUser`, `RevokePlatformUserSessions`, `SendPlatformUserAccessEmail` |
| `POST /api/platform/users/{userId}/memberships/{membershipId}/deactivate`, `/activate` | `platform.users.support` | `DeactivatePlatformMembership`, `ActivatePlatformMembership` |
| `GET /api/platform/roles` | `platform.memberships.read` | `GetPlatformTenantRoles` |
| `GET /api/platform/tenants/{tenantId}/memberships` | `platform.memberships.read` | `SearchPlatformTenantMemberships` |
| `PUT /api/platform/tenants/{tenantId}/memberships/{membershipId}/role` | `platform.memberships.roles.write` | `ChangePlatformMembershipRole` |

Las rutas `/api/platform/*` son del panel de superadmin (`Api/Endpoints/PlatformAdmin`), con una autorización provisional hasta SA-02. Contrato: [../platform-admin/api-contracts.md](../platform-admin/api-contracts.md). Efectos: [../platform-admin/tenant-directory.md](../platform-admin/tenant-directory.md) (tenants), [../platform-admin/user-directory.md](../platform-admin/user-directory.md) (usuarios y membresías) y [../platform-admin/membership-roles.md](../platform-admin/membership-roles.md) (roles). La validación del JWT (`AddAccessTokenStatusChecks`) rechaza al instante los tokens de un tenant suspendido, de una cuenta bloqueada, de una membresía desactivada, anteriores a una revocación de sesiones o cuyo rol ya no es el de la membresía (`identity.role_changed`; el refresh emite el rol nuevo).

Las políticas de rate limit se definen en el mismo archivo (`AddRateLimiter`) y ven la IP real del cliente detrás de un proxy de confianza ([../security/rate-limiting.md](../security/rate-limiting.md)).

## Errores

`Application/Authentication/IdentityErrors.cs`:

| Código | Cuándo |
|---|---|
| `identity.email_conflict` | Ya existe una cuenta con ese email. |
| `identity.invalid_credentials` | Email o contraseña incorrectos, o sin membresía activa en el tenant pedido. |
| `identity.tenant_required` | La operación necesita un tenant seleccionado. |
| `identity.invalid_refresh_token` | Refresh token inválido o caducado. |
| `identity.invalid_reset_token` | Token de recuperación inválido o caducado. |
| `identity.email_delivery_unavailable` | No se pudo enviar el correo de recuperación. |
| `identity.user_not_found` | El usuario no está en el tenant actual. |
| `identity.role_change_forbidden` | El usuario no puede asignar ese rol. |
| `identity.last_owner` | El tenant se quedaría sin Owner activo. |
| `identity.invalid_profile` | Datos de perfil inválidos. |
| `identity.invalid_role` | Rol de tenant inválido. |
| `identity.tenant_suspended` | Contraseña correcta, pero el tenant pedido (o todos los del usuario) está suspendido. Login responde 403. |
| `platform.*` | Errores del directorio global: `PlatformTenantErrors` en `Application/PlatformAdmin`. |

## Pruebas

`tests/Modules/Identity.Persistence.Tests`.
