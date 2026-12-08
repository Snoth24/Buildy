# Billing API

The Billing API is tenant-scoped. Subscription operations require the `billing.manage`
permission (Owner by default); the plan catalog is public. Prices are monthly and
expressed in minor currency units: `4900` means S/ 49.00. The initial limits and
prices are launch defaults and should be confirmed before commercial release.

## Plan catalog

| Plan | Monthly price | Websites | Pages per website | Storage | Custom domains | AI generations/month | Leads/month |
|---|---:|---:|---:|---:|---:|---:|---:|
| Free | S/ 0.00 | 1 | 5 | 500 MB | 0 | 5 | 100 |
| Pro | S/ 49.00 | 5 | 25 | 5,000 MB | 1 | 100 | 1,000 |
| Business | S/ 149.00 | 25 | 100 | 25,000 MB | 10 | 500 | 10,000 |

`IPlanLimitService` reads the authenticated tenant from `ITenantContext`. AI
generations and leads are counted by calendar month in UTC. Other usage counters
are cumulative and must be adjusted when a resource is removed. For
`PagesPerWebsite`, Sites should use `CheckScopedAsync` and
`RegisterScopedUsageAsync` with the website ID as the scope key.

## Routes

| Method | Route | Permission | Behavior |
|---|---|---|---|
| GET | `/api/billing/plans` | Public | Lists available plans and limits. |
| GET | `/api/billing/subscription` | `billing.manage` | Returns the tenant's active plan, status and any pending payment. |
| PUT | `/api/billing/subscription` | `billing.manage` | Selects a plan. Free changes apply immediately; paid changes return `202 Accepted` and remain pending manual verification. |
| POST | `/api/billing/subscription/renew` | `billing.manage` | Creates a pending manual payment request for renewal. The period advances after settlement. |
| POST | `/api/billing/subscription/cancel` | `billing.manage` | Schedules cancellation at the end of the current period. |

Paid plan requests do not grant paid limits while the payment is pending. The
initial manual provider returns payment instructions and a seven-day reference;
it does not process or verify money. A trusted operator/integration must call
`IBillingService.ConfirmManualPaymentAsync` after settlement. No tenant-facing
endpoint can self-confirm a payment. Provider integrations and automatic charging
are outside this task.

Every effective plan change, renewal request/confirmation and cancellation
request is recorded using the `plan.changed` audit action. Audit metadata contains
only plan codes and state, never payment credentials or personal data.
