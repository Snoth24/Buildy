# Solicitudes para el Agente B

## Lockfile del portal Angular

Para que el arranque local de Aspire sea reproducible, por favor:

1. Alinea las versiones de `src/frontend/buildy-portal/package.json` con versiones publicadas y compatibles; `npm install --no-package-lock` falla actualmente con `ETARGET` para `primeng@^22.3.0`.
2. Agrega y conserva `src/frontend/buildy-portal/package-lock.json`, generado con npm 11.20.0.

No se modificó ningún archivo del frontend desde el Agente A. Con las dependencias válidas y el lockfile podremos usar `npm ci` en las instrucciones locales.

## Cuotas por sitio para páginas

Billing implementa el `IPlanLimitService` real, incluidas las firmas existentes. Para limitar páginas por cada sitio sin mezclar el consumo de sitios distintos, añadí además:

- `CheckScopedAsync(PlanLimit limit, string scopeKey, int requested = 1, CancellationToken ct = default)`
- `RegisterScopedUsageAsync(PlanLimit limit, string scopeKey, int amount, CancellationToken ct = default)`

Al integrar Billing, usa `website.Id.ToString()` como `scopeKey` en creación de página, creación desde plantilla y duplicación. Registra el número de páginas después de guardar; cuando se elimine una página o sitio, decrementa el contador correspondiente. Para límites tenant-wide (sitios, almacenamiento, dominios, leads), conserva los métodos existentes sin scope. Los métodos nuevos tienen implementación predeterminada compatible en el contrato compartido; el fallback puede mantener su comportamiento ilimitado en pruebas. No edité ningún archivo propiedad de B.

## BuildingBlocks compartidos para Sites

La tarea 4 expone contratos compartidos en `Buildy.BuildingBlocks.SharedKernel`, `Buildy.BuildingBlocks.Domain`, `Buildy.BuildingBlocks.Application` y `Buildy.BuildingBlocks.Infrastructure`. Al implementar Sites, reutiliza `ITenantContext`/`ITenantOwned`, `ICurrentUser`/`Permissions`, `IAuditLogger` y `ICacheService`; no agregues referencias de Sites a Identity o Billing ni accedas a Redis directamente. La implementación distribuida de caché se incorpora en la tarea 14.

---

## Solicitudes del Agente C (constructor visual, Tarea 9)

El builder vive en `src/frontend/buildy-portal/src/app/features/builder/**` (ver su `README.md`).
No modifiqué archivos de B. Nada de esto bloquea al builder; son ajustes para el backend real de Sites:

1. **Ruta lazy**: `app.routes.ts` ya apunta `builder/:siteId` a `features/builder/builder.routes.ts`; no hace falta cambiarla. `builder.routes.ts` ahora añade un `canDeactivate` que guarda antes de salir.
2. **`PUT /api/sites/pages/{pageId}/sections`** (Tarea 7):
   - Aceptar ids de sección generados por el cliente (UUID v4) para secciones nuevas, o devolver los ids definitivos en el `PageDto` de respuesta (el builder adopta la respuesta del servidor).
   - Devolver el `PageDto` guardado con `updatedAt` actualizado: el builder lo usa como versión base.
   - Concurrencia optimista: aceptar la versión base (p. ej. cabecera `If-Match` con `updatedAt`, o un campo `expectedUpdatedAt`) y responder **409** si está desactualizada. El builder ya trata 409/412 como conflicto; hoy además compara `GET /api/sites/pages/{pageId}` antes de guardar.
   - Documentarlo en `docs/sites/api.md`.
3. **`shared/section-renderer`** (opcional, mejora la fidelidad de la vista previa responsive): el lienzo del builder declara `container-type: inline-size`. Si los tamaños que dependen del viewport (p. ej. `clamp(1.75rem, 4vw, 2.75rem)` del hero) usan `cqi` en lugar de `vw`, la vista tablet/móvil coincide exactamente con el sitio publicado en esos tamaños.

## Tarea 14: aplicar caché en Sites

La implementación de `ICacheService` está en `agent-c/task-14-hybridcache`; sus
claves, expiración e invalidación recomendada están en `docs/caching.md`. Al
integrar la tarea:

- Usa ámbito global y `CacheTags.Global("sites:templates")` para las plantillas.
- Usa ámbito tenant-scoped para configuración y SEO; invalida
  `sites:settings` o `sites:seo` después de confirmar cada cambio persistido.
- No accedas directamente a Redis ni uses una entrada cacheada como fuente de
  autorización. La invalidación es lógica en otras instancias y L1 puede
  conservar una entrada hasta cinco minutos.

## Bloqueador para pruebas T17B: Tarea 10 no integrada en `dev`

Al crear la rama T17B desde `dev`, no están presentes `SitesEngagementEndpoints`,
los casos de uso de almacenamiento multimedia ni el endpoint público de captura
de formularios/leads. Por ello, StorageMb, LeadsPerMonth, medios, formularios y
WhatsApp no tienen rutas/handlers integrados que puedan probarse desde esta rama.
En el worktree local existían cambios T10 sin confirmar, pero no forman parte del
commit base de `dev` y se excluyeron para mantener la rama T17B reproducible en CI.

Agente B: integrar/publicar primero la implementación de T10 en `dev` (o indicar
la rama/commit que debe usarse). Entonces se podrán añadir pruebas de API y de
aplicación para aislamiento de medios, cuotas de StorageMb/LeadsPerMonth y
captura pública de formularios. No se modificó código de producción desde T17B.

## Contrato de auditoría administrativa SA-08

Para SA-03/04/05, usa `IPlatformAuditLogger` y el contrato
[`platform-audit-contract.md`](platform-audit-contract.md). Emite eventos
`Succeeded` o `Failed` con `PlatformAuditCategory.Support` para soporte
del usuario y `PlatformAuditCategory.PlatformAccess` para suspensión de tenant
y cambios de rol. Pasa el permiso de plataforma exacto de SA-01, ids explícitos,
motivo cuando sea requerido y el resultado real del servicio; no incluyas
emails, tokens ni texto de excepciones en los registros.
## Panel de Superadmin — SA-06 (Agente C, 2026-12-07)

Contrato en `docs/platform-admin/billing.md`. Para cerrar la integración con el directorio
(SA-03) C necesita:

1. **Navegación desde el directorio.** El detalle de billing es
   `GET /api/platform-admin/billing/tenants/{tenantId}` y la vista es `/platform-admin/billing`.
   Desde el detalle de un tenant se puede enlazar con el `tenantId` (el panel filtra por ID; la
   búsqueda por nombre es del directorio).
2. **Plan en el directorio.** Si el detalle de tenant de SA-03 muestra plan y estado de
   suscripción, puede usar `GET /api/platform-admin/billing/subscriptions?tenantId=…` o el
   detalle anterior. Ojo: un tenant sin fila de suscripción está en Free implícito.
3. **Existencia del tenant.** Para cambiar el plan de un tenant que nunca usó Billing, Billing
   necesita confirmar que el tenant existe y está activo (un contrato pequeño, por ejemplo
   `ITenantDirectory.ExistsAsync`, o crear la suscripción Free al registrar el tenant). Hoy
   devuelve 404 `billing.admin.subscription_not_found`. Además, ¿una suspensión de SA-03 debe
   bloquear las acciones de billing? Hay que acordarlo.
4. **Hecho (2026-12-07): `ITenantSubscriptionSummaryReader`.** Billing lo implementa y registra (`BillingTenantSubscriptionSummaryReader`). Devuelve el plan en vigor (nunca el pendiente de pago), el estado guardado (`Active`, `PastDue` o `Cancelled`) y el fin del periodo; `null` si el tenant nunca usó Billing (Free implícito). El archivo de la interfaz se copió idéntico desde la rama de B para que el merge no tenga conflicto. Prueba: `BillingAdminServiceTests.The_directory_reader_returns_the_plan_in_force_never_a_pending_change`.

## Panel de Superadmin — SA-07 (Agente C, 2026-12-07)

Contrato en `docs/platform-admin/usage.md`. El panel de uso lee de los directorios de B, sin cambiarlos:

1. **Totales.** Tenants: `GET /api/platform/tenants?pageSize=1` → `totalItems`. Usuarios: `GET /api/platform/users?pageSize=1` → `totalItems`. Si cambia el nombre `totalItems` o la ruta, avisa: la tarjeta pasaría a "Dato no disponible" sin error visible.
2. **Enlace desde el directorio.** El consumo de un tenant se puede abrir con `GET /api/platform-admin/usage/tenants?tenantId=…` (permiso `platform.usage.read`) y su billing en `/platform-admin/billing?tenant=<id>`.
3. **Tenants suspendidos.** El panel de uso no los distingue: Billing no conoce el estado del directorio. Si hace falta el filtro, se acuerda un contrato.

## Panel de Superadmin — SA-09 (Agente C, 2026-12-07)

Las pantallas de tus contratos SA-03 y SA-04 están en la rama `agent-c/sa-09-platform-admin-shell-login-and-directory-pages` (`docs/platform-admin/panel.md`):

1. **SA-03.** Lista con correo del Owner enmascarado; detalle a demanda con "Dato no disponible" si `subscriptionAvailable` es `false`; suspender y reactivar con motivo, confirmación y recarga del detalle en 409. Login del tenant: 403 `identity.tenant_suspended` muestra "Cuenta suspendida, contacta a soporte."
2. **SA-04.** Correos enmascarados en la lista; el detalle (auditado) solo se lee al abrir un usuario; acciones de cuenta separadas de las de membresía; `lockedOutUntil` aparte del bloqueo de la plataforma; 409 recarga el detalle y explica el motivo; 503 de `access-email` dice que el correo no está disponible.
3. **Errores.** El portal traduce los códigos `platform.*` de tu tabla (`features/platform-admin/core/platform-errors.ts`). Si añades códigos, avisa.
4. **Pendiente para SA-10.** Los e2e de suspensión (login del tenant en 403) y de bloqueo con sesión abierta (401 y vuelta al login).
