# Roles de membresía desde la plataforma (SA-05)

Asignación de roles de tenant desde el panel de superadmin. El contrato HTTP está en [api-contracts.md](api-contracts.md#sa-05-roles-de-membresía).

## Qué se puede asignar

Solo los cuatro roles de tenant existentes: `Owner`, `Admin`, `Editor` y `Viewer`.

- **Permisos efectivos:** son los de `RolePermissionMap` (`BuildingBlocks.Domain.Security`). El panel los muestra, pero no los edita.
- **Fuera del MVP, a propósito:**
  - asignar permisos sueltos a un usuario;
  - editar las constantes de permisos;
  - dar permisos de plataforma a través de un rol de tenant. Ninguno de los cuatro incluye un permiso `platform.*`, y hay una prueba que lo verifica.

## Reglas

| Regla | Respuesta |
|---|---|
| El tenant y la membresía van explícitos en la ruta; la membresía debe ser de ese tenant | `404 platform.membership_not_found` |
| La membresía debe estar activa | `409 platform.membership_inactive` |
| El tenant conserva al menos un Owner activo (la misma regla que Identity) | `409 platform.last_owner` |
| El operador no cambia el rol de sus propias membresías | `409 platform.cannot_target_self` |
| Motivo obligatorio, de 5 a 500 caracteres | `400 platform.reason_required` |
| Asignar el rol que ya tiene | `409 platform.role_unchanged` |

Un tenant suspendido sí admite cambios de rol, por ejemplo para corregir el Owner antes de reactivarlo. La suspensión sigue impidiendo que alguien entre.

La escritura usa un `IdentityDbContext` fijado al tenant de la ruta, así que no puede tocar ninguna otra membresía.

## Efecto en las sesiones

El rol viaja dentro del JWT (claim `role`). Por eso, la validación del token (`AddAccessTokenStatusChecks`) lo compara con el rol actual de la membresía en el `tenant_id` del token:

- **Si no coinciden:** el token responde 401 y el refresh emite un token nuevo con el rol nuevo. El usuario no tiene que volver a iniciar sesión.
- **Caché:** el estado se guarda 30 s por usuario y tenant, y se borra en cada cambio de rol. Vale tanto para el panel como para `PUT /api/users/{userId}/role` del portal del tenant.
- **Tokens de plataforma:** no llevan `tenant_id`, así que no se compara ningún rol de tenant.

**Limitación:** la caché de roles del perfil (`identity:roles:*`, 1 minuto, por tenant) no se puede borrar desde una petición de plataforma, que no tiene tenant. `GET /api/users/me` puede mostrar el rol anterior hasta un minuto. Ninguna petición con el token anterior pasa la validación.

## Auditoría

- **Acción:** `platform.membership.role_changed`, con el recurso `TenantMembership` y su id.
- **Metadata:**
  - `outcome`;
  - `reason`: el motivo del operador si hubo éxito, el código de error si falló;
  - `source=platform-admin`;
  - `status`: el cambio de rol, por ejemplo `Editor->Admin`.

También se auditan los intentos rechazados. Nunca se registra el email.

## Roles personalizados: diseño para una tarea futura

No forman parte de esta implementación. Si llegaran a hacer falta, el diseño propuesto es:

1. **Datos:** una tabla `identity.TenantRoles` por tenant, con nombre y lista de permisos tomados **solo** del catálogo de tenant `Permissions.All`. Nunca permisos `platform.*`.
2. **Membresía:** `TenantMembership` pasaría a referenciar un rol por id. Los cuatro actuales quedarían como roles de sistema no editables.
3. **Cálculo de permisos:** `RolePermissionMap` se calcularía por tenant y se cachearía con su invalidación. El JWT seguiría llevando solo el nombre del rol, y la comparación de esta tarea ya cubre los cambios.
4. **Controles:** crear o editar un rol exigiría un permiso de plataforma propio, motivo y auditoría, con revisión en la matriz de SA-01. La regla del último Owner seguiría atada al rol de sistema `Owner`.

## Pruebas

- `Identity.Persistence.Tests/PlatformMembershipDirectoryTests` (5):
  - catálogo de roles sin permisos de plataforma;
  - membresías de un solo tenant con emails enmascarados;
  - cambio de rol limitado a esa membresía, con los permisos ganados y perdidos;
  - el refresh lleva el rol nuevo;
  - reglas del último Owner, roles inválidos, tenant equivocado, membresía inactiva y el operador sobre sí mismo;
  - invalidación desde el portal del tenant.
- `Api.Tests/PlatformAdmin/PlatformMembershipEndpointsTests` (6):
  - 401 y 403 en las tres rutas, incluso con un token del mismo tenant;
  - permisos de lectura y escritura separados;
  - errores HTTP;
  - token con el rol anterior rechazado; el token refrescado y el de plataforma pasan.
