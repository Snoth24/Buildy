# Panel de Superadmin — Suscripciones y pagos manuales (SA-06)

Responsable: Agente C. Código:

- Backend: `src/backend/Modules/Billing/Application/Contracts/Admin/`,
  `Modules/Billing/Infrastructure/Services/BillingAdminService.cs` y
  `Api/Endpoints/PlatformAdmin/PlatformBillingEndpoints.cs`.
- Portal: `src/frontend/buildy-portal/src/app/features/platform-admin/billing/`, en la ruta
  `/platform-admin/billing`.

## Qué permite

- Localizar suscripciones de cualquier tenant y filtrar por tenant (ID), plan, estado y
  "con pago pendiente".
- Listar las solicitudes de pago manual por estado, tenant y referencia.
- Ver el billing de un tenant: plan efectivo, estado, periodo, cancelación programada, cambio
  pendiente, límites vigentes y las 20 últimas solicitudes de pago.
- Acciones, todas con motivo obligatorio, confirmación explícita en la interfaz y auditoría:
  - confirmar un pago manual;
  - rechazar un pago manual;
  - solicitar un cambio de plan;
  - programar la cancelación al fin del periodo.

## Reglas

- **Sin atajos sobre Billing.** Las acciones ejecutan el `BillingService` existente con un
  contexto fijado al tenant objetivo, así que se aplican las mismas reglas que para el tenant:
  - un plan de pago crea una solicitud de pago y **no concede límites** hasta confirmarla;
  - Free se aplica en el momento;
  - solo puede haber un pago pendiente;
  - un pago vencido no se puede confirmar.
- **Tenant explícito.** Cada acción lleva el `tenantId` en la ruta.
  - Una referencia de pago de otro tenant devuelve 404 y no cambia nada.
  - Las lecturas entre tenants usan `IgnoreQueryFilters()` solo en las consultas de
    `BillingAdminService`; no se desactiva ningún filtro global.
- **Idempotencia.** Repetir "confirmar" sobre un pago confirmado (o "rechazar" sobre uno
  cancelado) devuelve 200 con `changed: false` y no cambia nada.
  - Confirmar y rechazar corren en una transacción serializable (SQL Server). Si dos
    operadores actúan a la vez, uno gana y el otro recibe el estado ya guardado, nunca una
    doble aplicación (por ejemplo, dos renovaciones).
  - Confirmar uno cancelado → 409. Rechazar uno confirmado → 409.
- **Ningún tenant se confirma su propio pago.** Las rutas exigen permisos de plataforma que
  ningún rol de tenant (`Owner`, `Admin`, `Editor`, `Viewer`) tiene. El
  `ConfirmManualPaymentAsync` del tenant sigue sin endpoint.
- **Estados reales.** Los pagos solo tienen `Pending`, `Confirmed` y `Cancelled`.
  - "Rechazado" es `Cancelled`, igual que una solicitud reemplazada o vencida al
    reconciliarse.
  - `isExpired` marca un `Pending` con la fecha de vencimiento ya pasada; es un dato
    derivado, no un estado guardado.
- **Sin suscripción = Free implícito.** Un tenant que nunca usó Billing no tiene fila de
  suscripción. El detalle lo muestra como Free; cambiarle el plan o cancelarlo devuelve 404
  `billing.admin.subscription_not_found`. Ver "Pendiente".
- **Sin facturas ni cobros automáticos.** El panel no muestra ingresos ni facturas porque el
  repositorio no los implementa.

## API (`/api/platform-admin/billing`)

| Método | Ruta | Permiso | Respuesta |
|---|---|---|---|
| GET | `/subscriptions?tenantId&planCode&status&hasPendingPayment&page&pageSize` | `platform.billing.read` | `{ items: BillingSubscriptionRow[], page, pageSize, total }` (`pageSize` máx. 100) |
| GET | `/payments?status&tenantId&reference&page&pageSize` | `platform.billing.read` | `{ items: BillingPaymentRow[], page, pageSize, total }` |
| GET | `/tenants/{tenantId}` | `platform.billing.read` | `BillingTenantDetail` (`subscription` null = Free implícito) |
| POST | `/tenants/{tenantId}/payments/{reference}/confirm` `{ reason }` | `platform.billing.payments.confirm` | `{ payment, subscription, changed }` |
| POST | `/tenants/{tenantId}/payments/{reference}/reject` `{ reason }` | `platform.billing.payments.confirm` | `{ payment, subscription, changed }` |
| POST | `/tenants/{tenantId}/plan-change` `{ planCode, reason }` | `platform.billing.subscriptions.write` | `BillingChangeResult` (`payment` ≠ null: pendiente de confirmar) |
| POST | `/tenants/{tenantId}/cancel-at-period-end` `{ reason }` | `platform.billing.subscriptions.write` | `BillingSubscriptionSummary` |

Los enums se serializan como texto: `Active|PastDue|Cancelled`, `Pending|Confirmed|Cancelled` y
`PlanChange|Renewal`. Las filas de pago no incluyen las instrucciones de pago.

`reason` debe tener entre 5 y 500 caracteres (se valida en el API y en el servicio).

| Error (`title` del ProblemDetails) | HTTP |
|---|---|
| `billing.admin.reason_required` | 400 |
| `billing.plan_not_found`, `billing.payment_not_found`, `billing.admin.subscription_not_found` | 404 |
| `billing.payment_not_pending` (ya no pendiente o vencido), `billing.payment_already_pending`, `billing.subscription_not_renewable`, `billing.admin.payment_cancelled`, `billing.admin.payment_already_confirmed` | 409 |
| Sin sesión / sin permiso de plataforma | 401 / 403 (sin cuerpo con datos del tenant) |

## Auditoría

Cada acción, exitosa o fallida, escribe una entrada con `IAuditLogger`:

- Acciones: `billing.admin.payment_confirmed`, `billing.admin.payment_rejected`,
  `billing.admin.plan_change_requested` y `billing.admin.cancellation_scheduled`.
- Recurso: `BillingAdmin`.
- Metadata: `source=platform-admin`, `targetTenantId`, `actorUserId`, `permission`, `reason`,
  `correlationId` (trace id), `outcome` (`applied`, `already_done` o `failed`) y, si falla,
  `errorCode`.

Las entradas `plan.changed` que escriben las reglas de Billing durante la acción llevan la misma
metadata del operador. No se registran las instrucciones de pago, tokens ni datos de pago.

**Limitación hasta SA-08.** El `LoggingAuditLogger` actual solo escribe las claves de su
allowlist (`reason`, `outcome`, `status`, `previousPlan`, `newPlan`, `source`…). Por eso
`targetTenantId`, `actorUserId`, `permission` y `correlationId` todavía no llegan al log, y el
tenant que registra es el de la sesión. El contrato de auditoría de plataforma es de A (SA-08);
la solicitud está en `docs/coordination/requests-to-agent-a.md`.

## Portal

`/platform-admin/billing` usa `authGuard` y queda fuera del shell del portal de tenants.

- Dos pestañas: "Solicitudes de pago", que arranca filtrada en pendientes, y "Suscripciones".
  Ambas con filtros, paginación del servidor y estados de carga, vacío y error.
- "Confirmar" solo aparece en pagos pendientes no vencidos; "Rechazar", en cualquier pendiente.
- El diálogo de acción describe el efecto y exige el motivo y la casilla "Entiendo el efecto".
  Hasta entonces el botón queda deshabilitado, así que un clic accidental no ejecuta nada.
- Un 401/403 muestra un mensaje genérico, sin el detalle del servidor.
- El portal no usa mocks en estas rutas: siempre llama al API.

El shell `/platform-admin`, la navegación y mostrar u ocultar acciones según el permiso son de
SA-09. Hoy el portal muestra las acciones y el API las rechaza (403) si falta el permiso.

## Dependencias y pendientes

- **A (SA-01/SA-02).** Los nombres de permiso son los de la matriz aprobada
  (`docs/security/platform-admin.md`): `platform.superadmin` y `platform.billing` tienen los
  tres; `platform.support` no tiene ninguno de Billing. La autorización real (login de
  plataforma `POST /api/platform/auth/login` y `PlatformRolePermissionMap`) está en la rama de
  A. Hasta que se integre en `dev`, **todas las rutas responden 403** (fallan cerradas).
  Cuando esté, `PlatformBillingPermissions` debe apuntar a las constantes de
  `PlatformPermissions`.
- **A (SA-08).** Contrato de auditoría de plataforma (ver "Limitación hasta SA-08").
- La matriz de SA-01 no pide doble control para confirmar pagos (solo para otorgar roles de
  plataforma): basta un operador con motivo y confirmación.
- **B (SA-03).** Buscar por nombre de tenant y navegar desde el directorio. Este panel filtra
  por ID de tenant.
- **B.** Saber si un tenant existe, para poder cambiar el plan de uno que nunca usó Billing
  (hoy devuelve 404).
- **Administración de precios y límites de planes.** No está incluida: el catálogo es fijo
  (`BuiltInPlans`).
