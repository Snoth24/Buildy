# Panel de Superadmin — Portal `/platform-admin` (SA-09)

Responsable: Agente C. Código en `src/frontend/buildy-portal/src/app/features/platform-admin/`.

El panel es una zona aparte del portal del tenant, con su propio login, su propia sesión y su
propio layout. El API autoriza cada llamada; el portal solo decide qué mostrar.

## Acceso y sesión

| Aspecto | Comportamiento |
|---|---|
| Login | `/platform-admin/login` → `POST /api/platform/auth/login` (SA-02, Agente A): correo, contraseña y código de verificación opcional |
| Sesión del tenant | No se usa ni se exige. Un Owner con sesión en el portal no entra al panel |
| Token | Se guarda **solo en memoria**. Recargar o abrir otra pestaña pide el login de nuevo; nada se escribe en `localStorage` ni en `sessionStorage` |
| Expiración | La sesión termina sola en `accessTokenExpiresAt`; no hay refresh. El login avisa "Tu sesión de plataforma expiró" |
| 401 de una ruta de plataforma | Termina la sesión y vuelve al login con `returnUrl`. Nunca dispara el refresh ni el logout del tenant |
| Mensaje de error del login | Uno solo para contraseña incorrecta, usuario inexistente o usuario sin acceso de plataforma; 429 pide esperar |
| `returnUrl` | Solo se aceptan rutas `/platform-admin/...` (sin redirecciones abiertas) |

Separación de tokens, en dos interceptores:

- `platformAuthInterceptor` (`core/platform-auth.interceptor.ts`) pone el token de plataforma
  solo en `/api/platform/*` y `/api/platform-admin/*`. Sin sesión de plataforma, esas llamadas
  salen sin token.
- `authInterceptor` (portal) ya no adjunta el token del tenant a esas rutas
  (`core/auth/platform-request.ts`).
- Las llamadas de plataforma no muestran el toast genérico: cada página muestra sus propios
  mensajes, sin el detalle del servidor en 401/403.

## Visibilidad por permisos

El token trae los roles (`roles` de la respuesta del login). `core/platform-permissions.ts` es
una copia de la matriz de SA-01 (`PlatformRolePermissionMap` de A):

| Sección | Ruta | Visible con |
|---|---|---|
| Resumen y uso | `usage` | `platform.usage.read` |
| Tenants | `tenants` | `platform.tenants.read` |
| Usuarios | `users` | `platform.users.read` |
| Suscripciones y pagos | `billing` | `platform.billing.read` |
| Auditoría | `audit` | `platform.audit.read`, `.read.support` o `.read.billing` |

- El menú muestra solo esas secciones. Entrar por URL a otra redirige a la primera permitida, o
  a "Sin secciones disponibles" si no hay ninguna.
- Los botones de cada acción dependen de su permiso:

  | Acción | Permiso |
  |---|---|
  | Suspender o reactivar un tenant | `platform.tenants.status.write` |
  | Acciones de cuenta y de membresía | `platform.users.support` |
  | Confirmar o rechazar un pago | `platform.billing.payments.confirm` |
  | Cambiar el plan o cancelar | `platform.billing.subscriptions.write` |

- Los enlaces entre secciones (tenant ↔ billing ↔ consumo ↔ usuario) aparecen solo si el
  destino es visible.
- Si la copia de la matriz quedara desactualizada, el portal podría ocultar un botón o
  mostrar uno que responde 403, pero nunca daría acceso.

## Secciones

- **Tenants** (contrato SA-03 de B):
  - búsqueda por nombre o ID, filtro de estado, orden y paginación en el servidor;
  - la lista enmascara el correo del Owner;
  - el detalle (correos completos) solo se abre al pulsar un tenant;
  - la suscripción muestra "Dato no disponible" si `subscriptionAvailable` es `false`, y
    "Free (sin suscripción)" si no hay fila;
  - suspender y reactivar piden motivo y confirmación. Un 409 cierra el diálogo, explica el
    motivo y recarga el detalle;
  - `?tenant=<id>` abre un tenant directamente.
- **Usuarios** (contrato SA-04 de B):
  - la lista enmascara los correos;
  - el detalle se lee solo al abrir un usuario, porque el API audita cada lectura;
  - las acciones están en dos bloques: **cuenta** (bloquear, desbloquear, revocar sesiones,
    correo de acceso), que afecta a todos sus tenants, y **membresía** (activar o desactivar),
    que afecta solo a ese tenant;
  - el bloqueo temporal por contraseñas (`lockedOutUntil`) se muestra aparte del bloqueo de la
    plataforma;
  - un 409 (`last_owner`, `user_locked`, estado ya cambiado) recarga el detalle y explica el
    motivo. Un 503 del correo dice que el servicio no está disponible;
  - `?user=<id>` abre un usuario directamente.
- **Suscripciones y pagos:** SA-06, ver [billing.md](billing.md).
- **Resumen y uso:** SA-07, ver [usage.md](usage.md). Ahora solo pide los totales a los
  directorios que el operador puede leer, y acepta `?tenant=<id>`.
- **Auditoría** (SA-08 de A):
  - registro de solo lectura, paginado;
  - una pestaña por alcance que el operador tenga: toda la plataforma, soporte o facturación;
  - los objetivos enlazan al tenant o al usuario;
  - consultar el registro también queda auditado por el API.

Todas las acciones críticas usan `ReasonDialogComponent`, que muestra:

- el efecto, en lenguaje claro;
- a quién afecta;
- el motivo obligatorio, de 5 a 500 caracteres, que queda en la auditoría;
- la casilla "Entiendo el efecto de esta acción".

El botón queda deshabilitado mientras falte algo o la llamada esté en curso.

## Portal del tenant

- El login del tenant muestra "Cuenta suspendida, contacta a soporte." cuando el API responde
  403 `identity.tenant_suspended` (pedido de B en SA-03).
- El interceptor de errores ya no muestra el código crudo en un toast para ese caso.

## Pruebas (Vitest)

| Spec | Cubre |
|---|---|
| `core/platform-session.spec.ts` | Matriz de roles; tokens separados por ruta; sin sesión no se envía token; 401 y expiración terminan la sesión; guards |
| `core/reason-dialog.component.spec.ts` | Motivo de 5 a 500 caracteres, confirmación obligatoria, reinicio por acción |
| `login/platform-login.component.spec.ts` | Login, mensaje único de credenciales, 429, `returnUrl` seguro |
| `shell/platform-shell.component.spec.ts` | Menú por roles (soporte, facturación, superadmin), logout |
| `tenants/…spec.ts` | Correo enmascarado, detalle a demanda, suscripción, suspender, 409, permisos |
| `users/…spec.ts` | Lectura auditada a demanda, cuenta frente a membresía, bloqueo temporal, 204 y 503, 409 `last_owner`, permisos |
| `audit/…spec.ts` | Alcances por rol, enlaces, 403 |
| `auth/login/login.component.spec.ts` | Mensaje de tenant suspendido |
| Specs de billing y uso | Ahora también cubren la visibilidad por permisos |

## Pendiente

- **e2e (SA-10):**
  - login de plataforma;
  - un tenant que no ve el panel;
  - suspensión con el login del tenant en 403;
  - bloqueo con la sesión abierta en 401;
  - confirmación de un pago.

  Requiere integrar SA-02/SA-08 (A) y SA-03/SA-04 (B).
- **Matriz duplicada.** La copia de la matriz está en el portal. Si A publica un endpoint con
  los permisos efectivos del operador (`GET /api/platform/me`), el portal debería usarlo en
  lugar de la copia.
- **Roles de membresía (SA-05).** Cambiar el rol de una membresía
  (`platform.memberships.roles.write`) espera el contrato de SA-05.
