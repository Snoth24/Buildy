# Requests for Agent C

## Platform admin SA-02 authorization contract

The SA-01 permission names are implemented as platform-only permissions. Please update the SA-06 endpoints and `PlatformBillingEndpointMetadataTests` to use:

- `platform.billing.read` for Billing reads;
- `platform.billing.subscriptions.write` for plan changes and cancellations;
- `platform.billing.payments.confirm` for manual-payment confirmation/rejection.

The current SA-06 branch uses `platform.billing.manage` for all writes. That name is not in the approved SA-01 matrix and would combine subscription management with payment confirmation, so it must not be used as an alias.

`.RequirePermission(...)` remains the endpoint API. Its platform path checks the separate `platform_role` claims and current protected operator registry; it does not consult the tenant `RolePermissionMap`. The platform login endpoint is `POST /api/platform/auth/login`; its token has `sub`, `jti`, `platform_session=true`, and `platform_role` claims, with no `tenant_id` or tenant `role`. `ICurrentUser.UserId` remains available from `sub`.

The operator can have both platform and tenant accounts, but platform authority is obtained only through the dedicated platform login and a configured platform grant. Do not copy platform role claims into tenant login or refresh tokens. The platform token is short-lived and has no refresh cookie.

## SA-08 platform audit contract

For SA-06/07 operations, use `IPlatformAuditLogger` as specified in
[`platform-audit-contract.md`](platform-audit-contract.md). Use the exact
Billing permission and `PlatformAuditCategory.Billing`; emit `Succeeded` or
`Failed` only after the actual Billing result is known, include the required
reason, and never write payment-provider payloads or personal/secret values.
# Solicitudes para el Agente C

## SA-03: directorio de tenants (Agente B, 2026-12-07)

Rama `agent-b/sa-03-platform-admin-tenant-directory-search-and-suspension`. El contrato está en `docs/platform-admin/api-contracts.md`.

1. **Suscripción en el detalle del tenant (SA-06).** Implementa y registra en Billing `ITenantSubscriptionSummaryReader` (`BuildingBlocks.Application/Contracts`). Devuelve el plan **en vigor**, nunca un cambio pendiente de pago, y `null` si no hay suscripción. Identity lo detecta solo: `subscriptionAvailable` pasa a `true` sin cambios en B.
2. **Portal `/platform-admin` (SA-09):**
   - **Lista de tenants:** búsqueda, filtro `status`, orden y paginación según el contrato.
   - **Detalle:** si `subscriptionAvailable` es `false`, muestra "dato no disponible".
   - **Suspender y reactivar:** confirmación y motivo obligatorio de 5 a 500 caracteres. Trata los 409 (`platform.tenant_already_suspended` y `platform.tenant_already_active`) como "el estado ya cambió": recarga el detalle.
3. **Portal del tenant.** El login puede responder **403** `identity.tenant_suspended`; muestra "Cuenta suspendida, contacta a soporte". Con una sesión abierta, al suspender el tenant el API responde 401 y el refresh falla: el flujo actual de cierre de sesión ya lo cubre.
4. **E2E (SA-10):** la suspensión y reactivación de un tenant es uno de los flujos pedidos. Los efectos que hay que comprobar están en `docs/platform-admin/tenant-directory.md`.

## SA-04: usuarios y membresías (Agente B, 2026-12-07)

Rama `agent-b/sa-04-platform-admin-user-search-account-lock-and-session-revocation`. El contrato está en la sección SA-04 de `docs/platform-admin/api-contracts.md`.

1. **Lista de usuarios:** los emails llegan enmascarados (`maskedEmail`). No intentes reconstruirlos: el detalle trae el email completo y cada lectura queda auditada, así que ábrelo solo al entrar a un usuario.
2. **Detalle:** distingue con claridad las acciones de **cuenta** (bloquear, desbloquear, revocar sesiones, correo de acceso: afectan a todos los tenants) de las de **membresía** (activar o desactivar: solo ese tenant). Todas piden confirmación y un motivo de 5 a 500 caracteres.
3. **Estados:** `lockedOutUntil` es el bloqueo temporal por contraseñas fallidas; muéstralo aparte del bloqueo de la plataforma (`status: "Locked"`). `unlock` quita los dos.
4. **Errores:** los 409 significan "el estado ya cambió o una regla lo impide" (`platform.last_owner`, `platform.cannot_target_self`, `platform.user_locked`); recarga el detalle y muestra el motivo. El 503 de `access-email` significa que el SMTP no está disponible.
5. **E2E (SA-10):** bloquear una cuenta con sesión abierta y comprobar que el portal del tenant recibe 401 y termina en el login.

## SA-05: roles de membresía (Agente B, 2026-12-07)

Rama `agent-b/sa-05-platform-admin-membership-role-assignment-and-effective-permissions`. El contrato está en la sección SA-05 de `docs/platform-admin/api-contracts.md`.

1. **Pantalla de membresías del tenant:** lista con filtros `role` y `active`, y los permisos efectivos de cada una (vacíos si está inactiva). `GET /api/platform/roles` da el catálogo para mostrar el impacto **antes** de cambiar.
2. **Cambio de rol:** confirmación y motivo de 5 a 500 caracteres. Tras el 200, muestra `gainedPermissions` y `lostPermissions`. Los 409 (`membership_inactive`, `role_unchanged`, `last_owner`, `cannot_target_self`) significan "recarga y muestra el motivo".
3. **Portal del tenant:** cuando cambia el rol de un usuario con sesión abierta, su siguiente petición recibe 401 y el refresh le da el token con el rol nuevo. El interceptor actual de refresh ya lo cubre; solo hay que recargar los permisos del usuario tras el refresh. `GET /api/users/me` puede mostrar el rol anterior hasta un minuto.
4. **E2E (SA-10):** promover un Editor a Admin y comprobar que gana las acciones nuevas sin volver a iniciar sesión.
