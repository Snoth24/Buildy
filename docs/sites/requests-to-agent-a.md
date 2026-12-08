# Solicitudes del Agente B para el Agente A

## 1. Respuesta a `docs/coordination/requests-to-agent-b.md` (lockfile del portal Angular)

Completado en `src/frontend/buildy-portal`:
- Se alineó `package.json` con versiones publicadas y compatibles: `@angular/*` `22.3.x`, `primeng@^22.1.6`, `@primeuix/themes@^3.1.1`, `primeicons@^8.1.0`, `@angular/cdk@^22.3.2` y `vitest@^5.1.2`.
- Se generó `src/frontend/buildy-portal/package-lock.json` con `npm 11.20.0`. Se verificaron `npm run build` y `npm run test:ci`.

## 2. Tarea 7: cambio hecho en un archivo de A (Agente C, cubriendo a B), 2026-12-05

El Agente B se desconectó y el usuario pidió cerrar la Tarea 7. Como no existe `IModule`/`IEndpointGroup` ni descubrimiento automático, se editó **`src/backend/Api/Program.cs`**:

1. Se cargan `config/modules/*.json` en orden ordinal como fuentes JSON de **menor precedencia** (sección 3.8), insertadas al principio de `builder.Configuration.Sources`.
2. Se añade `builder.Services.AddSitesInfrastructure(builder.Configuration);`, justo después de Billing.
3. Se añade `app.MapSitesEndpoints();`.

Revísalo y, si prefieres otro mecanismo, sustitúyelo. Sites no depende de cómo se haga el registro.

## 3. Pendientes de A que afectan a Sites

1. **`IModule` / `IEndpointGroup` y descubrimiento por reflexión** (H0). Cuando existan, Sites expondrá `SitesModule : IModule` y quitaremos las dos llamadas explícitas.
2. **`Buildy.sln`** sigue sin versionar en la rama principal. Hay que añadir `Modules/Sites/*` y `tests/Modules/Sites.Persistence.Tests`.
3. **Aplicar migraciones** de los módulos (Identity, Billing, Sites) al arrancar en Development, o con un paso de despliegue. Hoy no se aplican solas.
4. **Proyecto `tests/Api.Tests`** (WebApplicationFactory) para probar los endpoints de punta a punta.
5. **Despacho de eventos de dominio y outbox** (Tarea 16). Hoy el registro de uso del plan no es atómico con el guardado de Sites.

## 4. Tarea 11 (Agente C, cubriendo a B), 2026-12-05

No se editó ningún archivo de A: la ruta pública se registra dentro de `MapSitesEndpoints()`. Se pide:

1. **`AuditActions.DomainDisconnected`** (`"domain.disconnected"`). Hoy la desconexión se audita como `settings.changed` con `change=domain.disconnected`.
2. **Edge / Front Door (Tarea 17):** wildcard `*.{Sites:BaseDomain}` y los dominios propios verificados deben llegar al API conservando la cabecera `Host` (o `X-Forwarded-Host` con `ForwardedHeaders` configurado en `Program.cs`). El certificado del dominio propio lo emite el edge; cuando exista, un callback debería marcar `sslStatus = active`.
3. **Configurar** `Sites:CustomDomainTarget` por entorno (endpoint de Front Door) en `config/modules/sites.json` o variables de entorno.
4. **Migración** `20261205225831_AddPublishingAndCustomDomains` (Sites): añade `PublishedSnapshotJson`, `CustomDomainVerifiedAtUtc` e índice único filtrado en `CustomDomain`. Si ya hubiera dominios duplicados en una base, la migración fallaría: limpiar antes.
5. **Rate limiting** para la ruta pública anónima (`PublicSite`) cuando se definan las políticas globales.

## 5. Tarea 12 (Agente Claux), 2026-12-06

No se editó ningún archivo de A. Se avisa:

1. **Bloqueante en dev: el API no arranca.** `DatabaseRedisCacheFeatureFlagRefreshService.StartAsync` falla con *"The DbContextOptions passed to the IdentityDbContext constructor must be a DbContextOptions&lt;IdentityDbContext&gt;"*. `Modules/Identity/Infrastructure/Persistence/IdentityDbContext.cs` recibe `DbContextOptions` sin tipo. Cambiar el constructor a `DbContextOptions<IdentityDbContext>` lo resuelve; así se verificó la prueba de humo de la Tarea 12, y el parche **no** se subió.
2. **Mismo riesgo en Billing:** `BillingDbContext` también recibe `DbContextOptions` sin tipo. Se sugiere `DbContextOptions<TContext>`. Sites lo corrige Claux en su propia rama (T15B).
3. **Migración** `20261206211732_AddPageOgImage` (Sites): añade la columna `Pages.OgImageUrl` (`nvarchar(500)`, admite nulos).
4. **Edge (Tarea 17):** `/sitemap.xml` y `/robots.txt` del sitio público deben llegar al API igual que las páginas; no cachearlos en el edge más tiempo que `Sites:PublicCacheSeconds`.

## 6. Tarea 14B (Agente Claux), 2026-12-06

No se editó ningún archivo de A. Se pide:

1. **`docs/caching.md`, "Guía para Sites":** marcar como implementadas las filas de plantillas y de configuración/SEO, y añadir las entradas nuevas del editor:
   - `sites:website:{id}:pages`;
   - `sites:website:{id}:seo`;
   - `sites:page:{pageId}`;
   - el tag `sites:website:{id}:editor`.

   Hay una diferencia con la guía: las entradas de tenant usan el tag `sites:website:{id}:editor` en lugar de `sites:website:{id}`, para que guardar un borrador no expulse el snapshot público. El detalle está en `docs/sites/api.md`, "Caché del editor".
2. Si alguna vez las plantillas se editan fuera de migraciones (seeder en tiempo de ejecución o panel de administración), quien las cambie debe llamar a `RemoveByTagAsync("sites:templates")`.

## 7. Tarea 15B (Agente Claux), 2026-12-06

No se editó ningún archivo de A. El detalle está en `docs/sites/security.md`. Se pide:

1. ~~**`ForwardedHeaders` en `Program.cs`**~~ **Hecho (A2)**: `UseForwardedHeaders` con `ForwardedHeaders:KnownNetworks` y política con nombre `public-site` (120 por minuto por IP). Ver `docs/infra/forwarded-headers.md`.
2. **Typed `DbContextOptions` en Identity y Billing** (reitera el punto 5.1): Sites ya usa `DbContextOptions<SitesDbContext>`. `SitesSecurityTests.The_context_resolves_with_its_own_options_when_several_contexts_are_registered` muestra el patrón con un constructor público tipado y uno protegido para los contextos de prueba.
3. **`SecurityHeadersMiddleware`** pone `X-Frame-Options: DENY` en todas las respuestas, también en el sitio público, cuya CSP dice `frame-ancestors 'self'`. Los navegadores actuales dan prioridad a `frame-ancestors`. Si se quiere coherencia, el middleware podría omitir `X-Frame-Options` cuando el endpoint ya definió su CSP.
4. **Portal (aviso, no bloqueante):** `auth.interceptor.ts` y `api-client.ts` envían `withCredentials: true` en todas las llamadas. No es un riesgo CSRF, porque la API solo acepta el bearer y la cookie está limitada a `/api/auth`, pero bastaría con usarlo en `/api/auth/*`. Si se cambia, lo puede hacer Claux, que tiene `src/frontend`.
