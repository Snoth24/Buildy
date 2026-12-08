# Caché: HybridCache + Redis (Tarea 14)

Toda la caché de la plataforma pasa por `ICacheService` (`BuildingBlocks/Application/Caching`). Nadie accede a Redis directamente. La única excepción es el canal de invalidación descrito abajo, que vive dentro de la propia implementación.

## Mecanismo

- **Implementación:** `HybridCacheService` en `BuildingBlocks/Caching`, sobre `HybridCache`.
  - **L1:** memoria de cada instancia de la API.
  - **L2:** Redis, el recurso `redis` de Aspire (`ConnectionStrings:redis`), solo cuando existe la cadena de conexión y el feature flag `RedisCacheEnabled` está habilitado. En otro caso, solo se usa L1.
- **Registro:** `builder.Services.AddBuildyCaching(builder.Configuration)` en `Program.cs`. Configuración en la sección `Caching`:

  | Clave | Por defecto | Uso |
  |---|---|---|
  | `KeyPrefix` | `buildy` | Prefijo de todas las claves, tags y del canal. |
  | `DefaultExpiration` | `00:10:00` | Vida total si el llamador no indica `Expiration`. |
  | `LocalExpiration` | `00:00:30` | Vida máxima de la copia en L1. Es el límite de desfase si el canal de invalidación falla. |
  | `RedisConnectionName` | `redis` | Nombre de la cadena de conexión. |

## Feature flag de Redis

`IRedisCacheFeatureFlag` controla el uso de Redis para L2 y para el canal de invalidación. Identity lee la fila `RedisCacheEnabled` de `platform.FeatureFlags` al iniciar y refresca el estado cada 30 segundos. La migración de Identity crea la fila con valor inicial `false`; aplica la migración antes de iniciar la API. Si el proveedor no está registrado, Redis permanece deshabilitado. Los cambios del flag se aplican sin reiniciar la API.

Al deshabilitar Redis, las entradas ya presentes en L1 siguen disponibles hasta expirar; no se borran las claves existentes de Redis. El listener deja de suscribirse al canal de invalidación mientras el flag está apagado.

## Aislamiento entre tenants

| `CacheScope` | Clave real | Tag real |
|---|---|---|
| `Tenant` (por defecto) | `buildy:t:{tenantId}:{clave}` | `buildy:t:{tenantId}:tag:{tag}` |
| `Global` | `buildy:g:{clave}` | `buildy:g:tag:{tag}` |

- Con `Scope = Tenant` y sin tenant resuelto, la llamada **lanza una excepción**. Nunca cae a una entrada compartida.
- `RemoveAsync(clave)` y `RemoveByTagAsync(tag)` borran la entrada global y, si hay tenant resuelto, la de **ese** tenant. Un tenant nunca puede invalidar datos de otro.
- Por eso las claves no deben llevar el `tenantId`: el servicio ya lo añade.

## Consistencia entre instancias

1. Al borrar una clave o un tag, la instancia la quita de su L1 y, si Redis está habilitado, de Redis (L2).
2. Si Redis está habilitado, publica el borrado en el canal `buildy:cache-invalidation`.
3. Las demás instancias (`CacheInvalidationListener`) lo aplican a su L1 al momento.
4. Si Redis o el canal fallan, cada instancia deja de servir el dato al expirar su L1 (`LocalExpiration`, 30 s por defecto). La API arranca igual sin Redis.
5. Los fallos de la función que genera el valor no se cachean.

`HybridCache` escribe en Redis en segundo plano, así que otra instancia puede no ver una entrada recién creada durante unos milisegundos. Esto solo provoca un fallo de caché, nunca un dato incorrecto.

## Qué se cachea hoy

| Dato | Clave | Ámbito | Tag | Expira | Invalidación |
|---|---|---|---|---|---|
| Límites de un plan (`PlanLimitService`) | `billing:plans:limits:v2:{planId}` | Global | `billing:plans` | 1 h | `RemoveByTagAsync("billing:plans")` al cambiar planes (hoy solo cambian por migración o seed) |
| Lista de planes (`GET /api/billing/plans`) | `billing:plans:all:v2` | Global | `billing:plans` | 1 h | Igual |

**Qué no se cachea, a propósito:**

- **Suscripción y uso del tenant:** las cuotas deben ver al momento un cambio de plan o un consumo. Se leen siempre de la base, que es una fila indexada por tenant. Con la caché, cada comprobación de límites pasa de 2 consultas a 1.
- **Permisos:** se calculan con `RolePermissionMap`, un mapa estático en memoria. No hay lectura a base de datos que cachear.
- **Membresías y roles:** `IdentityService` cachea la asignación tenant/rol durante un minuto bajo `identity:roles:{userId}` y la invalida al cambiar el rol. Los roles del JWT siguen siendo la autoridad de autorización; no dependas exclusivamente de una copia cacheada para revocaciones inmediatas.

## Guía para Sites (Tareas 11 y 14B)

Todas las entradas de Sites están implementadas. Las claves y los tags se construyen en dos clases, y ningún otro archivo del módulo los escribe a mano:

- `Modules/Sites/Application/Caching/SitesCache.cs`: entradas del editor, por tenant;
- `Modules/Sites/Application/Publishing/PublishedSiteCache.cs`: entradas del sitio público, globales.

`{id:N}` es el Guid en formato `N`: 32 caracteres hexadecimales, sin guiones. Las claves de la tabla son las lógicas; `HybridCacheService` añade el prefijo de ámbito (ver "Aislamiento entre tenants").

### Entradas

| Dato | Clave | `CacheScope` | Tags | Expira | Estado |
|---|---|---|---|---|---|
| Catálogo de plantillas (`GetTemplateCatalogHandler`) | `sites:templates:{categoría}`, o `sites:templates:all` sin categoría. La categoría va en minúsculas | Global | `sites:templates` | 1 h (`SitesCache.TemplatesExpiration`) | Implementado. Una categoría de más de 40 caracteres, o con algo que no sea letra, dígito o `-`, no se cachea |
| Configuración y SEO del sitio (`GET /websites/{id}`, `GetWebsiteByIdHandler`) | `sites:website:{id:N}:config` | Tenant | `sites:website:{id:N}:editor` | 5 min (`SitesCache.EditorExpiration`) | Implementado |
| Lista de páginas del sitio (`GetWebsitePagesHandler`) | `sites:website:{id:N}:pages` | Tenant | `sites:website:{id:N}:editor` | 5 min | Implementado |
| Informe SEO del sitio (`GetSeoReportHandler`, T12) | `sites:website:{id:N}:seo` | Tenant | `sites:website:{id:N}:editor` | 5 min | Implementado |
| Detalle de una página (`GetPageByIdHandler`) | `sites:page:{pageId:N}` | Tenant | `sites:page:{pageId:N}` | 5 min | Implementado |
| Host público → id del sitio (`GetPublicPageHandler`) | `sites:host:{host}`, con el host normalizado | Global | `sites:hosts` | `Sites:PublicCacheSeconds`, acotado a 5–3600 s (300 por defecto) | Implementado (T11) |
| Snapshot publicado y host canónico (`GetPublicPageHandler`) | `sites:published:{websiteId:N}` | Global | `sites:website:{websiteId:N}` | Igual que el host | Implementado (T11) |

Detalles que importan al invalidar:

- **Las ausencias también se cachean**:
  - un id del editor que no existe (`CachedValue<T>` con `null`);
  - un host desconocido (`CachedHost` sin id);
  - un sitio sin publicar (`CachedSnapshot` sin JSON).

  Por eso, crear o publicar algo debe invalidar aunque antes no hubiera dato.
- **Tag del editor y tag del snapshot:** son distintos a propósito. `sites:website:{id:N}:editor` no borra el snapshot, así que guardar un borrador no cambia el sitio público. `sites:website:{id:N}` solo lo borran las acciones que cambian lo publicado.
- **La página tiene su propio tag**, porque su consulta solo conoce el `pageId`. Las acciones sobre todo el sitio borran el tag de cada página del sitio.
- **No se cachean:**
  - la lista de sitios del tenant;
  - la comprobación de slug;
  - las estadísticas del panel;
  - los formularios;
  - los leads;
  - los medios;
  - la configuración de WhatsApp.

### Qué invalida cada acción

Las acciones usan tres funciones de invalidación:

- **Editor** = `SitesCache.InvalidateWebsiteAsync`: borra `sites:website:{id:N}:editor` y `sites:page:{pageId:N}` de cada página del sitio.
- **Página** = `SitesCache.InvalidatePageAsync`: borra `sites:page:{pageId:N}` y `sites:website:{id:N}:editor`.
- **Snapshot** = `PublishedSiteCache.InvalidateWebsiteAsync`: borra `sites:website:{id:N}`. Con `hosts: true` también borra **Hosts**, es decir, `sites:hosts`.

Todas las llamadas ocurren después de `SaveChangesAsync`. Las rutas de archivo son relativas a `Modules/Sites/Application/UseCases/`.

| Acción | Invalida | Dónde |
|---|---|---|
| Crear un sitio (también duplicarlo o crearlo desde una propuesta de IA) | Nada: el sitio nuevo no tiene entradas y la lista de sitios no se cachea | `Websites/CreateWebsite.cs`, `DuplicateWebsite.cs` y `CreateWebsiteFromAiProposal.cs` |
| Editar un sitio (configuración, SEO del sitio, estilos, slug) | Editor. Si cambió el slug: también Snapshot y Hosts, para que el subdominio anterior deje de resolver | `Websites/UpdateWebsite.cs` |
| Eliminar un sitio | Editor, Snapshot y Hosts | `Websites/DeleteWebsite.cs` |
| Crear una página | Página (la nueva) | `Pages/PageUseCases.cs` (`CreatePageHandler`) |
| Guardar las secciones de una página | Página. El snapshot **no**: el sitio público sigue igual hasta republicar | `Pages/PageUseCases.cs` (`SavePageSectionsHandler`) |
| Título, slug o SEO de una página (T12) | Página, que incluye el informe SEO a través del tag del editor. El snapshot **no** | `Pages/UpdatePage.cs` (`UpdatePageHandler`) |
| Publicar | Editor, Snapshot y Hosts | `Websites/PublishWebsite.cs` (`PublishWebsiteHandler`) |
| Despublicar | Editor y Snapshot. Hosts no hace falta: el host sigue apuntando al sitio y el snapshot vacío da 404 | `Websites/PublishWebsite.cs` (`UnpublishWebsiteHandler`) |
| Conectar un dominio propio | Editor, Snapshot y Hosts | `Domains/CustomDomainUseCases.cs` (`ConnectCustomDomainHandler`) |
| Verificar un dominio | Editor. Si se encontró el registro DNS: también Snapshot y Hosts, porque cambian el host canónico y el host nuevo | `Domains/CustomDomainUseCases.cs` (`VerifyCustomDomainHandler`) |
| Desconectar un dominio | Editor, Snapshot y Hosts | `Domains/CustomDomainUseCases.cs` (`DisconnectCustomDomainHandler`) |
| Subir o borrar un medio | Nada: los medios no están en la caché de la aplicación. `GET /api/sites/public/media/{id}` responde con `Cache-Control: public, max-age={Sites:PublicCacheSeconds}` (y `Vary: Host`), así que una imagen borrada puede seguir viéndose ese tiempo en el navegador o el edge. Un 404 envía `no-store` | `Engagement/MediaUseCases.cs` y `Api/Endpoints/Sites/SitesEngagementEndpoints.cs` |
| Formularios y leads (captura pública y consultas) | Nada: no se cachean. Los formularios salen de las secciones, así que cambian con "Guardar las secciones" | `Engagement/LeadAndWebsiteSettingsUseCases.cs` (`CapturePublicLeadHandler`) |
| Configuración de WhatsApp | Editor. Si el sitio está publicado: también Snapshot (sin Hosts), porque el botón va dentro del snapshot. Corregido en `2363a10` | `Engagement/LeadAndWebsiteSettingsUseCases.cs` (`UpdateWhatsAppConfigHandler`) |

### Regla del edge (Front Door)

Las páginas públicas, `/sitemap.xml` y `/robots.txt` salen todas de la misma ruta (`PublicSiteEndpoints.cs`). Las imágenes públicas (`GET /api/sites/public/media/{id}`) siguen la misma regla y añaden `Vary: Host`, porque la respuesta depende del host (corrección B2-1):

- Si la respuesta es 200, la ruta envía `Cache-Control: public, max-age={Sites:PublicCacheSeconds}`, acotado a 0–3600 s.
- Si es 404 o cualquier otro estado, envía `no-store`.

Front Door, y cualquier CDN delante del API, **debe respetar el `Cache-Control` del origen** y no cachear estas respuestas más de `Sites:PublicCacheSeconds`:

- no configures una duración de caché que sobrescriba la del origen;
- no cachees los 404.

El motivo: al publicar o despublicar, el API solo invalida su propia caché. El edge no recibe ninguna purga, así que el desfase máximo visible es `PublicCacheSeconds`.

### Reglas

1. Las claves y los tags empiezan por el módulo (`sites:`, `billing:`…), y se construyen solo en `SitesCache` y `PublishedSiteCache`.
2. Se invalida por tag **después** de guardar en la base, nunca antes.
3. Los datos de un tenant usan siempre `CacheScope.Tenant`. La excepción es el sitio público: es anónimo, así que sus entradas son globales y van por ids únicos entre tenants.
4. Se cachean DTOs o records serializables con System.Text.Json, nunca entidades de EF.
5. Si añades una acción que cambia lo publicado, debe invalidar Snapshot. Si cambia qué host resuelve a qué sitio, también Hosts.

## Pruebas

- **`tests/BuildingBlocks.Tests/Caching`:**
  - aislamiento entre tenants;
  - fallo sin tenant;
  - entradas globales compartidas;
  - invalidación inmediata entre dos instancias, por clave y por tag;
  - convergencia sin canal;
  - un tenant no invalida a otro;
  - los errores no se cachean;
  - registro con y sin Redis.
- **`RedisCacheIntegrationTests`:** dos instancias contra un Redis real. Se activa con la variable `BUILDY_TEST_REDIS`, por ejemplo:

  ```bash
  docker run -d --name buildy-test-redis -p 6390:6379 redis:7-alpine
  BUILDY_TEST_REDIS=localhost:6390 dotnet test tests/BuildingBlocks.Tests/Caching
  ```

- **`tests/Modules/Billing.Persistence.Tests/BillingPlanCacheTests.cs`:**
  - el catálogo de planes se sirve desde la caché hasta que se invalida el tag;
  - un cambio de plan se aplica al momento;
  - la lista de planes se comparte entre tenants.
