# Panel de superadmin: contratos del API

Contratos que publica el Agente B para que el Agente C conecte el portal (`/platform-admin`). Hoy cubre **SA-03, el directorio global de tenants**, **SA-04, usuarios y membresías** ([más abajo](#sa-04-usuarios-y-membresías)) y **SA-05, roles de membresía** ([más abajo](#sa-05-roles-de-membresía)).

Todas las rutas cuelgan de `/api/platform` y exigen un **permiso de plataforma**, nunca un rol de tenant (ver [Autorización](#autorización)).

## Autorización

| Permiso | Rutas |
|---|---|
| `platform.tenants.read` | `GET /api/platform/tenants`, `GET /api/platform/tenants/{tenantId}` |
| `platform.tenants.status.write` | `POST /api/platform/tenants/{tenantId}/suspend`, `POST /api/platform/tenants/{tenantId}/reactivate` |
| `platform.users.read` | `GET /api/platform/users`, `GET /api/platform/users/{userId}` |
| `platform.users.support` | Bloquear, desbloquear, revocar sesiones, correo de acceso y activar o desactivar una membresía (SA-04) |
| `platform.memberships.read` | `GET /api/platform/roles`, `GET /api/platform/tenants/{tenantId}/memberships` |
| `platform.memberships.roles.write` | `PUT /api/platform/tenants/{tenantId}/memberships/{membershipId}/role` |

Leer y cambiar el estado son permisos distintos: quien solo tiene `status.write` no puede leer el directorio. Los nombres son los de la matriz de SA-01 (`docs/security/platform-admin.md`, Agente A).

**Provisional hasta SA-02 (Agente A).** Hoy la política exige un usuario autenticado cuyo token lleve el claim `platform_permission` con el permiso exacto (`PlatformAdminAuthorization`, en `Api/Endpoints/PlatformAdmin`).

- Ningún flujo de Buildy emite todavía ese claim. Por eso todas las rutas responden 401 o 403 a todo el mundo, y fallan cerradas.
- `Owner`, `Admin`, `Editor` y `Viewer` llegan en el claim `role`. `RolePermissionMap` no tiene permisos de plataforma, así que nunca satisfacen la política.

Cuando SA-02 publique sus políticas y el bootstrap del primer operador, A sustituye `PlatformAdminAuthorization.Require`. Los nombres de permiso de esta tabla son los de la matriz de SA-01.

| Situación | Respuesta |
|---|---|
| Sin token o token inválido | 401 |
| Token sin el permiso de la ruta (incluidos todos los roles de tenant) | 403 |
| Token cuyo `tenant_id` está suspendido | 401 en cualquier ruta del API |
| Token de una cuenta bloqueada por la plataforma, de una membresía desactivada o emitido antes de revocar las sesiones | 401 en cualquier ruta del API |
| Token de tenant cuyo rol ya no es el de la membresía | 401 en cualquier ruta del API; el refresh emite uno con el rol nuevo |

## `GET /api/platform/tenants`

Búsqueda paginada. Filtra, ordena y pagina en SQL, en una sola consulta por página.

| Parámetro | Tipo | Por defecto | Notas |
|---|---|---|---|
| `search` | texto, máximo 200 | — | Parte del nombre, o el id exacto del tenant |
| `status` | `active` \| `suspended` | todos | Sin distinguir mayúsculas |
| `sort` | `createdAt` \| `name` \| `status` | `createdAt` | Desempate por id |
| `descending` | bool | `true` | |
| `page` | int | 1 | Menor que 1 cuenta como 1 |
| `pageSize` | int | 20 | Se acota entre 1 y 100 |

Respuesta `200`:

```json
{
  "items": [
    {
      "id": "8a3c…",
      "name": "Veterinaria Patitas",
      "status": "Active",
      "createdAt": "2026-12-01T15:04:05+00:00",
      "activeMembers": 3,
      "maskedOwnerEmail": "d***@example.com"
    }
  ],
  "page": 1,
  "pageSize": 20,
  "totalItems": 1,
  "totalPages": 1
}
```

- `maskedOwnerEmail` es el correo enmascarado del Owner activo más antiguo, o `null` si no hay ninguno. Las listas enmascaran los contactos (SA-01); el detalle los muestra completos.
- `activeMembers` cuenta solo las membresías activas.

Errores `400`: `platform.invalid_filter` (`status` o `sort` desconocidos) y `platform.invalid_search` (búsqueda de más de 200 caracteres).

## `GET /api/platform/tenants/{tenantId}`

Respuesta `200`:

```json
{
  "id": "8a3c…",
  "name": "Veterinaria Patitas",
  "status": "Suspended",
  "createdAt": "2026-12-01T15:04:05+00:00",
  "statusChangedAt": "2026-12-07T10:00:00+00:00",
  "statusReason": "Contracargos repetidos",
  "owners": [{ "userId": "…", "displayName": "Ana", "email": "ana@example.com" }],
  "activeMembers": 3,
  "inactiveMembers": 1,
  "subscriptionAvailable": false,
  "subscription": null
}
```

- `statusReason` y `statusChangedAt` describen el **último** cambio de estado (suspensión o reactivación).
- `subscriptionAvailable` es `false` mientras Billing no registre `ITenantSubscriptionSummaryReader` (pedido al Agente C, SA-06). El portal debe mostrar "dato no disponible".
- Con el lector registrado:
  - `subscription` es `{ planCode, planName, status, currentPeriodEndUtc }`;
  - es `null` si el tenant no tiene suscripción.

Error `404`: `platform.tenant_not_found`.

## `POST /api/platform/tenants/{tenantId}/suspend` y `/reactivate`

Cuerpo:

```json
{ "reason": "Contracargos repetidos" }
```

El motivo es obligatorio, de 5 a 500 caracteres tras quitar espacios. Se guarda en el tenant y se audita. El operador es el `sub` del token; el cliente no lo envía.

Respuesta `200`: el detalle actualizado, con la misma forma que `GET /{tenantId}`.

| Código | Error | Cuándo |
|---|---|---|
| 400 | `platform.reason_required` | Motivo ausente, corto o largo |
| 400 | `platform.operator_required` | El token no trae un `sub` válido |
| 404 | `platform.tenant_not_found` | El tenant no existe |
| 409 | `platform.tenant_already_suspended` | Suspender un tenant ya suspendido |
| 409 | `platform.tenant_already_active` | Reactivar un tenant activo |

Los efectos de suspender están en [tenant-directory.md](tenant-directory.md).

## Errores que ve el usuario del tenant

`POST /api/auth/login` responde **403** `identity.tenant_suspended` si la contraseña es correcta pero el tenant pedido está suspendido, o si todos los tenants del usuario lo están. Con contraseña incorrecta sigue siendo 401, sin revelar el estado.

## SA-04: usuarios y membresías

Distinguen la **cuenta** (afecta a todos los tenants de la persona) de una **membresía** (afecta solo a ese tenant). Las acciones de soporte piden el cuerpo `{ "reason": "…" }`, con un motivo de 5 a 500 caracteres. El operador es el `sub` del token. Los efectos están en [user-directory.md](user-directory.md).

### `GET /api/platform/users`

Permiso `platform.users.read`. La búsqueda, el filtro, el orden y la paginación van en SQL.

| Parámetro | Tipo | Por defecto | Notas |
|---|---|---|---|
| `search` | texto, máximo 200 | — | Parte del email o del nombre, o el id exacto del usuario |
| `status` | `active` \| `locked` | todos | `locked` = bloqueada por la plataforma |
| `sort` | `createdAt` \| `displayName` \| `email` | `createdAt` | |
| `descending`, `page`, `pageSize` | | `true`, 1, 20 | Igual que en tenants (máximo 100) |

Respuesta `200` (misma forma de página que tenants):

```json
{
  "items": [
    {
      "id": "…",
      "displayName": "Ana Perez",
      "maskedEmail": "a***@example.com",
      "emailConfirmed": true,
      "status": "Active",
      "createdAt": "2026-12-01T15:04:05+00:00",
      "activeMemberships": 2
    }
  ],
  "page": 1, "pageSize": 20, "totalItems": 1, "totalPages": 1
}
```

Error `400`: `platform.invalid_filter` o `platform.invalid_search`.

### `GET /api/platform/users/{userId}`

Permiso `platform.users.read`. Muestra el email completo, así que **cada lectura se audita** (`platform.user.viewed`).

```json
{
  "id": "…",
  "displayName": "Ana Perez",
  "email": "ana@example.com",
  "emailConfirmed": true,
  "status": "Locked",
  "createdAt": "2026-12-01T15:04:05+00:00",
  "lockedAt": "2026-12-07T10:00:00+00:00",
  "lockedOutUntil": null,
  "sessionsRevokedAt": "2026-12-07T10:00:01+00:00",
  "activeSessions": 0,
  "memberships": [
    {
      "membershipId": "…",
      "tenantId": "…",
      "tenantName": "Veterinaria Patitas",
      "tenantStatus": "Active",
      "role": "Owner",
      "isActive": true,
      "createdAt": "2026-12-01T15:04:05+00:00"
    }
  ]
}
```

- `lockedOutUntil`: bloqueo temporal por contraseñas fallidas. No lo pone el panel; `unlock` lo quita.
- `activeSessions`: refresh tokens vigentes en todos los tenants.

Error `404`: `platform.user_not_found`.

### Acciones de soporte

Todas piden el permiso `platform.users.support`. Las que cambian algo devuelven `200` con el detalle actualizado.

| Ruta (`POST /api/platform/users/{userId}/…`) | Qué hace |
|---|---|
| `lock` | Bloquea la cuenta: el inicio de sesión falla y todas las sesiones terminan al instante |
| `unlock` | Quita el bloqueo de la plataforma o el temporal por contraseñas fallidas |
| `sessions/revoke` | Termina todas las sesiones en todos los tenants; la persona puede volver a entrar |
| `access-email` | Reenvía el flujo de acceso existente: el correo de recuperación de contraseña. Responde `204` |
| `memberships/{membershipId}/deactivate` | Desactiva solo esa membresía y termina sus sesiones en ese tenant |
| `memberships/{membershipId}/activate` | Reactiva esa membresía |

| Código | Error | Cuándo |
|---|---|---|
| 400 | `platform.reason_required`, `platform.operator_required` | Motivo inválido o token sin `sub` |
| 404 | `platform.user_not_found` | El usuario no existe |
| 404 | `platform.membership_not_found` | La membresía no existe o no es de ese usuario |
| 409 | `platform.user_already_locked`, `platform.user_not_locked` | El estado ya era ese |
| 409 | `platform.cannot_target_self` | El operador intenta bloquear su propia cuenta |
| 409 | `platform.user_locked` | Correo de acceso a una cuenta bloqueada: primero hay que desbloquearla |
| 409 | `platform.membership_already_active`, `platform.membership_already_inactive` | El estado ya era ese |
| 409 | `platform.last_owner` | Desactivar la membresía dejaría al tenant sin Owner activo |
| 503 | `platform.email_delivery_unavailable` | El correo no se pudo enviar (SMTP sin configurar o caído) |

## SA-05: roles de membresía

Solo se asignan los cuatro roles de tenant existentes: `Owner`, `Admin`, `Editor` y `Viewer`. Sus permisos salen de `RolePermissionMap` y **no se editan** desde el panel. Ningún rol de tenant da permisos de plataforma. Los efectos están en [membership-roles.md](membership-roles.md).

### `GET /api/platform/roles`

Permiso `platform.memberships.read`. Devuelve los roles y los permisos que da cada uno, para que el operador vea el impacto antes de cambiarlo.

```json
[
  { "role": "Owner", "permissions": ["sites.read", "sites.write", "…", "billing.manage", "users.manage"] },
  { "role": "Admin", "permissions": ["…todo menos billing.manage"] },
  { "role": "Editor", "permissions": ["sites.read", "sites.write", "sites.publish", "leads.read", "media.manage", "ai.use"] },
  { "role": "Viewer", "permissions": ["sites.read", "leads.read"] }
]
```

### `GET /api/platform/tenants/{tenantId}/memberships`

Permiso `platform.memberships.read`.

- **Parámetros:** `role` (uno de los cuatro), `active` (bool), `page` y `pageSize` (por defecto 20, máximo 100).
- **Orden:** activas primero, luego por antigüedad.

```json
{
  "items": [
    {
      "membershipId": "…",
      "tenantId": "…",
      "userId": "…",
      "displayName": "Luis",
      "maskedEmail": "l***@example.com",
      "role": "Editor",
      "isActive": true,
      "createdAt": "2026-12-01T15:04:05+00:00",
      "effectivePermissions": ["sites.read", "sites.write", "sites.publish", "leads.read", "media.manage", "ai.use"]
    }
  ],
  "page": 1, "pageSize": 20, "totalItems": 1, "totalPages": 1
}
```

Una membresía inactiva trae `effectivePermissions: []`.

| Código | Error |
|---|---|
| 400 | `platform.invalid_role` (filtro `role` desconocido) |
| 404 | `platform.tenant_not_found` |

### `PUT /api/platform/tenants/{tenantId}/memberships/{membershipId}/role`

Permiso `platform.memberships.roles.write`. Tanto el tenant como la membresía van explícitos en la ruta.

```json
{ "role": "Admin", "reason": "Ahora administra el sitio" }
```

Respuesta `200`:

```json
{
  "membership": { "…": "como en la lista, con el rol nuevo" },
  "previousRole": "Editor",
  "gainedPermissions": ["domains.manage", "sites.delete", "users.manage"],
  "lostPermissions": []
}
```

| Código | Error | Cuándo |
|---|---|---|
| 400 | `platform.invalid_role` | No es uno de los cuatro roles (por nombre; números no) |
| 400 | `platform.reason_required`, `platform.operator_required` | Motivo inválido o token sin `sub` |
| 404 | `platform.membership_not_found` | No existe o no es de ese tenant |
| 409 | `platform.membership_inactive` | Primero hay que reactivarla (SA-04) |
| 409 | `platform.role_unchanged` | Ya tiene ese rol |
| 409 | `platform.last_owner` | El tenant se quedaría sin Owner activo |
| 409 | `platform.cannot_target_self` | El operador intenta cambiar su propia membresía |
