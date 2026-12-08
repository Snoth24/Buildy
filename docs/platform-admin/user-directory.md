# Usuarios y membresías de la plataforma (SA-04)

Operación y efectos de las acciones sobre usuarios del panel de superadmin. El contrato HTTP está en [api-contracts.md](api-contracts.md#sa-04-usuarios-y-membresías).

## Cuenta o membresía

| Alcance | Acciones | Afecta |
|---|---|---|
| **Cuenta** (`AspNetUsers`) | Bloquear, desbloquear, revocar sesiones, correo de acceso | Todos los tenants de la persona |
| **Membresía** (`TenantMemberships`) | Activar, desactivar | Solo ese tenant; las demás membresías no cambian |

Las escrituras de una membresía usan un `IdentityDbContext` fijado a su tenant. Así no pueden tocar otro tenant, y la validación de escrituras tenant-scoped sigue activa.

## Modelo

`identity.AspNetUsers` gana dos columnas (migración `AddPlatformUserLockAndSessionRevocation`):

- `LockedByPlatformAt`: la cuenta está bloqueada por un operador.
- `SessionsRevokedAt`: se rechazan los access tokens emitidos antes de este instante.

La migración **no se aplica sola**: `dotnet ef database update --project src/backend/Modules/Identity/Infrastructure --context IdentityDbContext`, con `BUILDY_SQL_CONNECTION_STRING`.

## Efectos

| Acción | Inicio de sesión | Refresh tokens | Access tokens ya emitidos |
|---|---|---|---|
| Bloquear cuenta | Falla con 401, igual que una contraseña incorrecta (`LockoutEnd` al máximo) | Revocados en todos los tenants, y sello de seguridad nuevo | 401 al instante |
| Desbloquear | Vuelve a funcionar; también limpia el bloqueo por contraseñas fallidas | — | — |
| Revocar sesiones | Sigue funcionando | Revocados en todos los tenants, y sello de seguridad nuevo | 401 si se emitieron antes de la revocación |
| Desactivar membresía | Falla para ese tenant y sigue en los demás | Revocados solo los de ese tenant | 401 para los tokens de ese tenant |
| Activar membresía | Vuelve a funcionar en ese tenant | — | — |

**Comprobación al instante.** La validación del JWT (`AddAccessTokenStatusChecks`, en Identity) consulta el estado de acceso de cada petición autenticada: bloqueo, membresía del `tenant_id` del token y `SessionsRevokedAt`.

- **Caché:** global de 30 s por usuario y tenant, con la etiqueta `identity:access:user:{id}`. Cada acción la borra en todos los nodos.
- **Precisión:** el `nbf` del token tiene precisión de segundos, así que `SessionsRevokedAt` se redondea al segundo siguiente. Un token emitido en el mismo segundo de la revocación también se rechaza.
- **Bloqueo por contraseñas fallidas:** **no** termina las sesiones abiertas. Así, nadie puede echar a un usuario de su sesión adivinando contraseñas. Solo el bloqueo de la plataforma lo hace.

**Lo que no cambia:**

- la contraseña del usuario: el panel nunca la ve ni la cambia;
- sus datos y sus otras membresías;
- el rol de cada membresía (eso es SA-05).

La caché de roles del perfil (`identity:roles:*`, 1 minuto, por tenant) puede mostrar el rol anterior hasta un minuto. Las peticiones de esa membresía ya son rechazadas igualmente.

## Correo de acceso

No existe un flujo de invitación. El "flujo de acceso existente" es la **recuperación de contraseña**: el mismo token y el mismo correo que `POST /api/auth/forgot-password`.

La diferencia está en el resultado. La ruta pública siempre responde éxito, para no revelar si un email existe. El panel, en cambio, informa al operador si el envío falló (`503 platform.email_delivery_unavailable`).

**Prerrequisito:** SMTP configurado en `Identity:Email:Smtp` (host, puerto, remitente). Sin él, cada envío responde 503 y queda auditado como fallo.

## Reglas que se preservan

- **Último Owner:** desactivar la membresía del único Owner activo responde `409 platform.last_owner`.
- **El operador no puede bloquear su propia cuenta:** `409 platform.cannot_target_self`.
- **Visibilidad (SA-01):** la lista enmascara los emails. El detalle los muestra completos y cada lectura se audita.
- Nunca se devuelven hashes, refresh tokens ni tokens de recuperación.

## Auditoría

Las acciones se registran con `IAuditLogger`, con éxito o con fallo:

- `platform.user.viewed`;
- `platform.user.locked`, `platform.user.unlocked`;
- `platform.user.sessions_revoked`;
- `platform.user.access_email_sent`;
- `platform.membership.deactivated`, `platform.membership.activated`.

Cada entrada lleva el recurso (`User` o `TenantMembership`) y su id. La metadata solo usa claves del allowlist:

- `outcome`;
- `reason`: el motivo del operador si hubo éxito, el código de error si falló;
- `source=platform-admin`;
- `status`: estado nuevo y refresh tokens revocados.

Nunca se registra el email.

**Pendiente de SA-08 (Agente A):** el actor y el correlation id en la propia entrada.

## Pruebas

- `Identity.Persistence.Tests/PlatformUserDirectoryTests` (7):
  - búsqueda con emails enmascarados y filtros;
  - detalle auditado;
  - bloqueo con sus efectos en todos los tenants;
  - desbloqueo, incluido el bloqueo por contraseñas fallidas, que no termina sesiones;
  - revocación de sesiones y su precisión de segundo;
  - membresía desactivada solo en su tenant, con la regla del último Owner;
  - correo de acceso y fallo de entrega.
- `Api.Tests/PlatformAdmin/PlatformUserEndpointsTests` (11):
  - 401 y 403 en las ocho rutas, incluido el permiso de tenant `users.manage`;
  - permisos de lectura y de soporte separados;
  - errores HTTP;
  - tokens de una cuenta bloqueada o anteriores a la revocación, rechazados.
