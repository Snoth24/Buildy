# Módulo Billing

**Responsabilidad:** catálogo de planes, suscripción de cada tenant, pagos (hoy manuales) y **cuotas del plan**. Es el único módulo que decide si un tenant puede consumir un recurso: Sites y AI le preguntan a través de `IPlanLimitService`.

- Código: `src/backend/Modules/Billing/{Domain,Application,Infrastructure}`.
- Endpoints: `src/backend/Api/Endpoints/Billing/BillingEndpoints.cs`.
- Esquema: `billing`.
- Precios, límites por plan y rutas: [../api/billing.md](../api/billing.md). Caché del catálogo: [../caching.md](../caching.md).

## Entidades

| Entidad | Ámbito | Descripción |
|---|---|---|
| `BillingPlan` | Global | Plan con código, precio mensual en céntimos (`MonthlyPriceMinorUnits`, moneda `PEN`) y un máximo por cada `PlanLimit`. Sembrado desde `BuiltInPlans`: `free`, `pro`, `business`. |
| `Subscription` | Tenant (una por tenant) | Plan actual, periodo (`CurrentPeriodStart`/`End`), `SubscriptionStatus` (`Active`, `PastDue`, `Cancelled`) y, si lo hay, un cambio de plan pendiente de pago. |
| `BillingPayment` | Tenant | Pago con referencia del proveedor, importe, instrucciones, vencimiento, `PaymentPurpose` (`PlanChange`, `Renewal`) y `PaymentStatus` (`Pending`, `Confirmed`, `Cancelled`). |
| `BillingUsage` | Tenant | Contador por (límite, ámbito, inicio de periodo). Los límites mensuales usan el día 1 del mes en UTC; el resto, un periodo fijo. |

Cuotas (`PlanLimit`, en BuildingBlocks): `Websites`, `PagesPerWebsite`, `StorageMb`, `CustomDomains`, `AiGenerationsPerMonth`, `LeadsPerMonth`.

Si la suscripción no está activa o su periodo ya terminó, se aplican los límites del plan Free.

## Casos de uso

`IBillingService` (`Application/Contracts/IBillingService.cs`), implementado por `BillingService`:

| Método | Qué hace |
|---|---|
| `GetPlansAsync` | Catálogo de planes (cacheado, global). |
| `GetCurrentSubscriptionAsync` | Plan, estado y pago pendiente del tenant. |
| `ChangePlanAsync` | Pasar a Free se aplica al momento (y anula un pago pendiente); un plan de pago crea un pago pendiente con el proveedor. |
| `RequestRenewalAsync` | Crea un pago pendiente para renovar; el periodo avanza al confirmarlo. |
| `CancelAtPeriodEndAsync` | Programa la cancelación al final del periodo. |
| `ConfirmManualPaymentAsync` | Liquida un pago pendiente por su referencia. **No tiene endpoint**: hoy se invoca desde código o pruebas. |

`IPlanLimitService` (BuildingBlocks), implementado por `PlanLimitService`:

| Método | Qué hace |
|---|---|
| `CheckAsync` / `CheckScopedAsync` | ¿Cabe `requested` más? Devuelve `PlanCheckResult` (permitido, actual, máximo, motivo). La versión scoped cuenta por recurso, p. ej. páginas por sitio. |
| `RegisterUsageAsync` / `RegisterScopedUsageAsync` | Suma (o resta, para recursos que se liberan) uso. Vuelve a comprobar el límite y lanza `PlanLimitExceededException` si otra petición lo agotó antes. El consumo mensual no se puede restar. |
| `ReleaseUsageAsync` | Devuelve consumo mensual al periodo en que se registró, solo para compensar un fallo al guardar. |

Pagos: `IPaymentProvider`, con una sola implementación, `ManualPaymentProvider` (transferencia verificada a mano).

## Eventos

Ninguno. `BillingDbContext` hereda de `ModuleDbContext`, así que tiene la tabla `billing.OutboxMessages`, pero Billing no publica eventos ni procesa su outbox todavía.

## Endpoints

| Método y ruta | Permiso | Nombre |
|---|---|---|
| `GET /api/billing/plans` | Público | `GetBillingPlans` |
| `GET /api/billing/subscription` | `billing.manage` | `GetCurrentSubscription` |
| `PUT /api/billing/subscription` | `billing.manage` | `ChangeBillingPlan` |
| `POST /api/billing/subscription/renew` | `billing.manage` | `RequestSubscriptionRenewal` |
| `POST /api/billing/subscription/cancel` | `billing.manage` | `CancelSubscription` |

## Errores

`Application/Contracts/BillingErrors.cs`:

| Código | Cuándo |
|---|---|
| `billing.plan_not_found` | El plan pedido no existe. |
| `billing.payment_already_pending` | Ya hay un pago de suscripción pendiente. |
| `billing.payment_not_found` | El pago no existe. |
| `billing.payment_not_pending` | El pago ya no está pendiente o venció. |
| `billing.subscription_not_renewable` | La suscripción actual no se puede renovar. |

`PlanLimitExceededException` (con el `PlanCheckResult`) señala una cuota agotada en el registro de uso. Los módulos consumidores traducen el resultado de la comprobación a su propio error, p. ej. `Sites.PlanLimitExceeded`, o a un 429 en AI.

## Pruebas

`tests/Modules/Billing.Persistence.Tests`. Las cuotas también se prueban desde Sites con el `PlanLimitService` real (`Sites.Persistence.Tests/SitesT10EngagementTests.cs`).
