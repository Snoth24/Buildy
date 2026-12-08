# Panel de Superadmin — Uso y alertas de cuota (SA-07)

Responsable: Agente C. Código:

- Backend: `Modules/Billing/Application/Contracts/Admin/PlatformUsageContracts.cs`,
  `Modules/Billing/Infrastructure/Services/PlatformUsageService.cs` y
  `Api/Endpoints/PlatformAdmin/PlatformUsageEndpoints.cs`.
- Portal: `src/frontend/buildy-portal/src/app/features/platform-admin/usage/`, en la ruta
  `/platform-admin/usage`.

## Qué muestra

| Indicador | Fuente | Sin dato |
|---|---|---|
| Tenants | Directorio de tenants (SA-03): `GET /api/platform/tenants?pageSize=1` → `totalItems` (`platform.tenants.read`) | "Dato no disponible" |
| Usuarios | Directorio de usuarios (SA-04): `GET /api/platform/users?pageSize=1` → `totalItems` (`platform.users.read`) | "Dato no disponible" |
| Con suscripción y tenants por plan vigente | `billing.Subscriptions` | — |
| Pagos pendientes | `billing.Payments` en `Pending` y sin vencer | — |
| Consumo total del periodo | Libro de cuotas `billing.Usages` | — |
| Alertas de cuota (cerca, en el límite, excedido) | `billing.Usages` contra el plan vigente | — |
| Consumo por tenant, peor cuota primero | `billing.Usages` contra el plan vigente | — |

- Si el operador no tiene el permiso de un directorio, o la ruta aún no está desplegada, la
  tarjeta dice "Dato no disponible". No se estima ni se rellena con ceros, y no salta ningún
  aviso de error.
- **Sin ingresos.** Los pagos son manuales y no hay facturación, así que el panel no muestra
  montos cobrados.

## Reglas de cálculo

- **Periodo actual.**
  - `AiGenerationsPerMonth` y `LeadsPerMonth` cuentan el mes calendario UTC en curso
    (`PeriodStart` = día 1). El consumo de meses anteriores no suma.
  - El resto es el valor actual del libro (`PeriodStart` = epoch): sitios, almacenamiento,
    dominios, páginas y objetos por sitio.
- **Cuotas por sitio.** `PagesPerWebsite` y `ObjectsPerWebsite` muestran el sitio más lleno
  (`MAX` por `ScopeKey`), porque el límite se aplica por sitio. El total del periodo sí suma
  todos los sitios.
- **Plan vigente.** Es el plan de una suscripción `Active` con el periodo sin vencer. En
  cualquier otro caso es Free: sin suscripción, vencida, cancelada, o con un cambio pendiente
  de pago, porque un plan de pago no concede límites hasta que se confirma.
- **Estados.**

  | Estado | Condición |
  |---|---|
  | `Ok` | Por debajo del 80 %, o la cuota no tiene límite (`max` = null) |
  | `Near` | Desde el 80 % (`QuotaThresholds.NearPercent`) hasta antes del límite |
  | `AtLimit` | Uso igual al límite: no se puede crear más |
  | `Over` | Uso por encima del límite: pasa tras bajar de plan; el contenido se conserva |

- **Solo aparecen tenants con consumo registrado.** Un tenant sin uso en el libro no figura en
  la lista; el total de tenants viene del directorio.
- **Rendimiento.** Todo se calcula en SQL:
  - agrupación, plan vigente (subconsulta correlacionada), porcentaje, estado, filtros, orden y
    paginación;
  - el detalle de una página es una sola consulta adicional, limitada a los tenants de esa
    página;
  - `pageSize` máximo 100.

  La prueba `The_aggregations_translate_to_sql_server` comprueba con `ToQueryString()` que las
  consultas se traducen al proveedor de SQL Server, sin evaluación en cliente.

## API (`/api/platform-admin/usage`)

| Método | Ruta | Permiso | Respuesta |
|---|---|---|---|
| GET | `/overview` | `platform.usage.read` | `PlatformUsageOverview` |
| GET | `/tenants?tenantId&planCode&minState&limit&page&pageSize` | `platform.usage.read` | `{ items: TenantUsageRow[], page, pageSize, total }` |

- `minState`: `Ok`, `Near`, `AtLimit` u `Over`; incluye ese estado y los peores. El portal
  abre con `Near`, es decir, con las alertas.
- `limit`: un `PlanLimit`. Limita el cálculo a esa cuota.
- Los enums viajan como texto.
- Un valor de enum inválido devuelve 400.

`PlatformUsageOverview`:

| Campo | Contenido |
|---|---|
| `generatedAtUtc`, `monthStartUtc` | Momento del cálculo e inicio del mes en curso (UTC) |
| `tenantsWithSubscription` | Tenants con fila de suscripción |
| `tenantsByPlan[]` | `{ planCode, planName, tenants }` por plan vigente |
| `subscriptionsByStatus[]` | `{ status, subscriptions }` |
| `pendingPayments` | Pagos en `Pending` sin vencer |
| `totals[]` | `{ limit, total, monthly }`: consumo total del periodo por cuota |
| `tenantsWithUsage` | Tenants con consumo registrado |
| `tenantsNearLimit`, `tenantsAtLimit`, `tenantsOverLimit` | Tenants por su peor cuota |

`TenantUsageRow`:

| Campo | Contenido |
|---|---|
| `tenantId`, `planCode` | Tenant y su plan vigente |
| `worstState`, `worstPercent` | Su peor cuota |
| `quotas[]` | `{ limit, used, max, percent, state }`, la peor primero; `max: null` = sin límite |

## Seguridad y privacidad

- Ningún rol de tenant concede `platform.usage.read`. Lo verifica la prueba
  `PlatformUsageEndpointMetadataTests`.
- Lecturas entre tenants:
  - `IgnoreQueryFilters()` solo se usa dentro de `PlatformUsageService`;
  - no se desactiva ningún filtro global.
- Solo se devuelven IDs de tenant, códigos de plan y cifras. No hay nombres, emails, contactos
  ni datos de pago, por eso la lectura no se audita. Si SA-08 decide auditar las vistas
  agregadas, basta con llamar a `IAuditLogger` en los dos endpoints.
- En el portal, 401 y 403 muestran mensajes genéricos sin el detalle del servidor.
- Las cifras de los directorios piden una sola fila (`pageSize=1`). La lista de usuarios
  devuelve el email enmascarado y su lectura no se audita: solo se audita el detalle.

## Pruebas

- `Billing.Persistence.Tests/PlatformUsageServiceTests.cs`, 5 pruebas:
  - indicadores;
  - orden y plan vigente, incluidos el tenant que bajó de plan (`Over`) y el pago pendiente
    que no concede Pro;
  - filtros y paginación;
  - plataforma vacía;
  - traducción a SQL Server.
- `Api.Tests/PlatformAdmin/PlatformUsageEndpointMetadataTests.cs`: el permiso de cada ruta, y
  que ningún rol de tenant lo tiene.
- Portal:
  - `platform-usage.component.spec.ts`: indicadores, "Dato no disponible", barras y enlace a
    Billing, filtros, 403 y estado vacío;
  - `platform-usage-api.service.spec.ts`: una fila por directorio, sin aviso de error, `null`
    con 403/404;
  - en Billing: apertura de un tenant con `?tenant=`.

## Pendiente

- **Consumo sin registrar.** El libro de cuotas solo refleja lo que Sitios e IA registran con
  `IPlanLimitService`. Si un módulo crea contenido sin registrarlo, el panel no lo ve.
- **Sin histórico.** Solo se muestra el periodo actual; no hay series mensuales. Hace falta
  un job de instantáneas si se quieren tendencias.
- **Al integrar SA-02,** `PlatformUsagePermissions.Read` pasa a ser
  `PlatformPermissions.UsageRead` de A. El valor es el mismo.
- **Navegación.** La navegación del panel y la visibilidad por permisos llegan con SA-09.
  Hoy se entra por URL: `/platform-admin/usage`.
