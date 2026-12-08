# Buildy Sites: API del módulo

> **Implementado (Tareas 7 y 13-B):** dominio, persistencia (`SitesDbContext`, esquema `sites`, migración `InitialSitesSchema`), lecturas Dapper y los endpoints de la tabla siguiente.
> **Pendiente (Tareas 10–12):** medios, formularios/leads, WhatsApp, dominios propios y SEO por página. Se listan al final.

Todos los endpoints viven bajo `/api/sites` y requieren un JWT con `tenant_id`. Cada uno valida el permiso con `.RequirePermission(...)` y la pertenencia al tenant con `ICurrentTenant` y el filtro global de `ModuleDbContext`. Un recurso de otro tenant responde **404**, nunca 403, para no revelar que existe. Los errores se devuelven como `ProblemDetails` y el código de error va en `title` (por ejemplo `Sites.SlugAlreadyInUse`).

## Endpoints implementados

| Método | Ruta | Permiso | Notas |
|---|---|---|---|
| GET | `/templates` | `sites.read` | Catálogo activo (Dapper). Las 5 plantillas se siembran en la migración (`HasData`). |
| GET | `/dashboard/stats` | `sites.read` | Totales de sitios, publicados, páginas y leads del tenant. |
| GET | `/websites?page=&pageSize=` | `sites.read` | `PaginatedResult<WebsiteListItemDto>`. |
| GET | `/websites/check-slug?slug=&excludeWebsiteId=` | `sites.read` | Disponibilidad **global** del subdominio. |
| GET | `/websites/{id}` | `sites.read` | `WebsiteDto` con el resumen de sus páginas. |
| POST | `/websites` | `sites.write` | Crea el sitio en blanco (con una página "Inicio" y un hero) o desde `templateId`. Cuotas `Websites` y `PagesPerWebsite`. 201 / 400 / 403 / 409. Audita `site.created`. |
| PUT | `/websites/{id}` | `sites.write` | Nombre, slug, descripción y SEO global. 409 si el slug está ocupado. Audita `site.updated`. |
| POST | `/websites/{id}/clone` | `sites.write` | Duplica el sitio con sus páginas y secciones, en borrador. Cuotas como en la creación. Audita `site.duplicated`. |
| POST | `/from-ai-proposal` | `sites.write` | Crea un sitio **en borrador** desde una propuesta de Laby AI que el usuario revisó y aprobó (ver abajo). Cuotas como en la creación. 201 / 400 / 403 / 409. Audita `site.created` con `source=laby-ai`. |
| DELETE | `/websites/{id}` | `sites.delete` | 204. Libera el uso de `Websites`, `PagesPerWebsite` y, si tenía dominio propio, `CustomDomains`. Audita `site.deleted`. |
| POST | `/websites/{id}/publish` | `sites.publish` | Publica o republica: congela el contenido actual en un **snapshot** (`PublishedSnapshotJson`) que es lo que sirve el sitio público. `publishedUrl = https://{slug}.{Sites:BaseDomain}`. Audita `site.published`. |
| POST | `/websites/{id}/unpublish` | `sites.publish` | Estado `unpublished`; el sitio público responde 404. Audita `site.unpublished`. |
| POST | `/websites/{id}/domains/connect` | `domains.manage` | Body `{ customDomain }`. Normaliza (minúsculas, sin esquema ni ruta, IDN a punycode) y rechaza IPs, nombres de una etiqueta y el dominio de la plataforma. Único en toda la plataforma. Cuota `CustomDomains`. Devuelve `DomainVerificationResultDto` (ver abajo). 200 / 400 / 403 / 404 / 409. Audita `domain.connected`. |
| POST | `/websites/{id}/domains/verify` | `domains.manage` | Consulta el TXT por DNS. Si coincide: `status = verified`, `sslStatus = pending` (el HTTPS lo emite el edge) y audita `domain.verified`. Si no: `status = failed` (se puede reintentar). Un dominio ya verificado no vuelve a `failed`. 200 / 404. |
| DELETE | `/websites/{id}/domains` | `domains.manage` | 204. Quita el dominio, libera la cuota `CustomDomains`; el sitio sigue en su subdominio. |
| GET/HEAD | `/{**path}` (sin `/api`) | anónimo | **Sitio público** por cabecera `Host` (ver "Publicación"). |
| GET | `/websites/{id}/pages` | `sites.read` | Páginas con sus secciones. |
| POST | `/websites/{id}/pages` | `sites.write` | Crea una página. Cuota `PagesPerWebsite` por sitio. 201 / 403. |
| GET | `/pages/{pageId}` | `sites.read` | Página y secciones, que es lo que carga el constructor. |
| PUT | `/pages/{pageId}/sections` | `sites.write` | Guarda la lista completa y ordenada de secciones (ver abajo). 200 / 400 / 404 / 409; 403 `Sites.PlanLimitExceeded` si los lienzos agregan objetos por encima de `ObjectsPerWebsite` ([canvas.md](canvas.md)). |
| GET | `/websites/{id}/canvas-objects/usage` | `sites.read` | Objetos de lienzo guardados en el sitio y límite del plan: `{ websiteId, current, limit (null = sin límite), planName, canAdd }`. 200 / 404. |
| PUT | `/pages/{pageId}` | `sites.write` | Título, URL (slug) y SEO de la página (ver "SEO"). Los campos omitidos no cambian. 200 / 400 / 404 / 409 (`Sites.PageSlugAlreadyInUse`). Audita `site.updated` con `change=page.seo`. |
| GET | `/websites/{id}/seo/report` | `sites.read` | Advertencias SEO de todas las páginas: `{ websiteId, errorCount, warningCount, issues: [{ pageId, code, severity, field, message, sectionId? }] }`. |

### Publicación y sitio público (Tarea 11)

- **Snapshot:** al publicar se guarda `PublishedSiteSnapshot` (nombre, estilos globales, SEO, WhatsApp, páginas con secciones **visibles**). Las ediciones posteriores del constructor no se ven en el sitio público hasta volver a publicar.
- **Resolución del host** (`GetPublicPageHandler`), anónima:
  1. `{slug}.{Sites:BaseDomain}` → sitio con ese slug.
  2. Cualquier otro host → sitio con ese `CustomDomain` **verificado**.
  3. Sólo se sirve si `status = published`. Host desconocido, sitio no publicado, el propio `BaseDomain` o una ruta inexistente → 404 HTML (`no-store`).
  - La búsqueda ignora el filtro de tenant pero sólo devuelve el id y el snapshot publicado; nunca contenido en borrador.
- **Ruta:** `/` es la página de inicio, `/servicios` la página con ese slug. Las rutas `/api/*` no coincidentes siguen devolviendo 404 normal; `/health` y `/openapi` tienen prioridad.
- **Render** (`PublishedSiteRenderer`): HTML estático sin scripts. Todo texto se codifica; URLs sólo `http(s)`, `mailto`, `tel`, `#ancla` y rutas del sitio; imágenes sólo `https` o rutas del sitio; colores sólo hex; estilos de sección sólo `backgroundColor`, `textColor`/`color`, `padding` y `textAlign`. Incluye título, description, keywords, `noindex`, canonical, Open Graph, navegación y botón flotante de WhatsApp. Los formularios se muestran deshabilitados hasta la Tarea 10.
- **Cabeceras:** `Content-Security-Policy: default-src 'none'; img-src https: data:; style-src 'unsafe-inline'; base-uri 'none'; form-action 'self'; frame-ancestors 'self'`, `X-Content-Type-Options: nosniff`, `Referrer-Policy`, `Cache-Control: public, max-age={Sites:PublicCacheSeconds}`.
- **Caché** (`PublishedSiteCache`, ámbito Global): host → id (`sites:host:{host}`, tag `sites:hosts`, también para hosts desconocidos) y id → snapshot (`sites:published:{id}`, tag `sites:website:{id}`). Se invalidan después de guardar al publicar, despublicar, cambiar el slug, eliminar y conectar, verificar o desconectar dominios.

### Pruebas locales con subdominios gratuitos

El AppHost local pasa `Sites:BaseDomain` al API; por defecto usa `buildy.localhost`. Los nombres bajo `.localhost` resuelven a la propia máquina, así que no hace falta registrar DNS. Al publicar, la URL local será `https://{slug}.buildy.localhost:7050/`. Este dominio solo funciona en el equipo donde se ejecuta Aspire.

Para que HTTPS sea confiable en el navegador, instala `mkcert`, crea una CA local y un certificado wildcard, y guarda las rutas fuera del repositorio:

```powershell
winget install --id FiloSottile.mkcert --exact --scope user
# Abre una terminal nueva si `mkcert` no aparece en PATH tras la instalación.
mkcert -install
$certDir = Join-Path $env:LOCALAPPDATA "Buildy\certs"
New-Item -ItemType Directory -Force $certDir | Out-Null
mkcert -cert-file "$certDir\buildy-localhost.pem" `
  -key-file "$certDir\buildy-localhost-key.pem" `
  "*.buildy.localhost" buildy.localhost localhost 127.0.0.1 ::1
dotnet user-secrets set "LocalSiteCertificate:Path" "$certDir\buildy-localhost.pem" `
  --project src\backend\AppHost\Buildy.AppHost.csproj
dotnet user-secrets set "LocalSiteCertificate:KeyPath" "$certDir\buildy-localhost-key.pem" `
  --project src\backend\AppHost\Buildy.AppHost.csproj
```

Reinicia Aspire después de configurar las rutas. El AppHost las entrega a Kestrel y usa el certificado solo si están configuradas ambas. En Windows, `curl.exe --ssl-no-revoke -i https://demo.buildy.localhost:7050/` verifica el nombre y la confianza local sin intentar consultar una CRL pública para la CA de desarrollo. Un 404 es normal si `demo` no existe o no está publicado. Para pruebas públicas se necesita un dominio real, DNS wildcard y routing/TLS en Front Door o el ingress; `.localhost` no es accesible desde Internet.

### Dominios propios

`DomainVerificationResultDto`:

```json
{
  "customDomain": "www.minegocio.pe",
  "status": "pending | verified | failed",
  "sslStatus": "none | pending",
  "verificationRecord": { "type": "TXT", "name": "_buildy-verify.www.minegocio.pe", "value": "buildy-<token>" },
  "routingRecord": { "type": "CNAME", "name": "www.minegocio.pe", "value": "<Sites:CustomDomainTarget>" },
  "verifiedAt": null
}
```

Configuración (`Sites:*`): `DomainVerificationPrefix` (por defecto `_buildy-verify`), `CustomDomainTarget` (por defecto `sites.{BaseDomain}`) y `PublicCacheSeconds` (300). La verificación usa `IDomainVerifier` (implementación `DnsDomainVerifier` con DnsClient, timeout 5 s). El certificado HTTPS y el enrutado del dominio al API los hace el edge (Front Door, Tarea 17); hasta entonces `sslStatus` queda en `pending`.

### SEO (Tarea 12)

`PUT /pages/{pageId}` acepta la forma del portal (`UpdatePageRequest`):

```json
{
  "title": "Servicios",
  "slug": "nuestros-servicios",
  "seo": {
    "title": "Servicios veterinarios en Lima",
    "description": "Vacunas, consultas y cirugías.",
    "keywords": ["veterinaria", "vacunas"],
    "noIndex": false,
    "ogImageUrl": "https://cdn.example/og.png"
  }
}
```

- **Validación (400):**
  - título de página de 1 a 150 caracteres;
  - título SEO de hasta 120 caracteres; descripción de hasta 320; palabras clave de hasta 500 (como texto `"a, b"` o como arreglo);
  - imagen social solo `https` o ruta del sitio;
  - la URL de la página de inicio es siempre `/`;
  - el slug se normaliza y no puede ser una ruta reservada del sitio público (`api`, `health`, `alive`, `openapi`, `media`, `forms`, `sitemap`, `robots`, `favicon`).
- **URL duplicada en el mismo sitio:** 409.
- **Advertencias del editor** (`SeoRules`, replicadas en el portal en `core/utils/seo-warnings.ts` con los mismos códigos):

  | Código | Severidad | Cuándo |
  |---|---|---|
  | `title.missing` / `title.tooLong` / `title.tooShort` | aviso / aviso / info | Título SEO vacío, más de 60 caracteres o menos de 10 |
  | `title.duplicate` | aviso | Dos páginas con el mismo título efectivo |
  | `description.missing` / `tooLong` / `tooShort` | aviso / aviso / info | Descripción vacía, más de 160 caracteres o menos de 50 |
  | `slug.duplicate` | error | Dos páginas con la misma URL |
  | `home.noIndex` | aviso | La página de inicio no es indexable |
  | `image.altMissing` | aviso | Sección de imagen visible sin `alt`, o imagen de galería sin `alt` ni leyenda |

- **Al publicar**, los metadatos quedan en el snapshot y el sitio público genera:
  - `<title>`, `description`, `keywords` y `robots` (`index, follow` o `noindex, nofollow`);
  - `canonical`, Open Graph (`og:site_name`, `og:title`, `og:description`, `og:url`, `og:image` absoluta) y Twitter Card.
  - Las URL canónicas usan el **host principal**: el dominio propio verificado o, si no hay, el subdominio.
  - Los cambios de SEO se ven después de volver a publicar.
- **`/sitemap.xml`:** páginas indexables con `lastmod` igual a la fecha de publicación.
- **`/robots.txt`:** `Allow: /`, `Disallow: /api/` y la línea `Sitemap:`.
- **SEO de sitio** (`Website.SeoJson`): `defaultTitle`, `defaultDescription`, `keywords`, `ogImage` y `noIndex`. Con `noIndex` activo, `robots.txt` responde `Disallow: /`, el sitemap queda vacío y todas las páginas llevan `noindex`.

### Guardar secciones (`PUT /pages/{pageId}/sections`)

Cuerpo: un arreglo en el orden final.

```json
[
  { "id": "6f0c…", "type": "hero", "name": "Portada",
    "props": { "headline": "Hola" }, "styles": { "backgroundColor": "#fff" }, "isVisible": true }
]
```

- **`id`**: si coincide con una sección existente del mismo `type`, esa sección se actualiza y conserva su id. Si falta o no se reconoce (por ejemplo, un id temporal del cliente), se crea una sección nueva. Las secciones que no vienen en el arreglo se eliminan.
- **`type`**: una de las 12 `SectionTypes` (sección 3.10). Se admiten como máximo 100 secciones por página.
- **`props` / `styles`**: deben ser **objetos JSON** de hasta 64 KB, con un máximo de 8 niveles y 5000 caracteres por texto. En cualquier otro caso la respuesta es 400 `Sites.InvalidSectionContent`.
- **Sanitización en el servidor:**
  - Se eliminan etiquetas y bloques `<script>` en todos los textos.
  - Los valores que empiezan por `javascript:`, `vbscript:` o `data:` se vacían. La comprobación ignora mayúsculas, espacios y caracteres de control.
  - En `styles` se descartan los valores con `url(`, `expression(`, `;` o `@import`.
  - El frontend sanitiza también por su lado; la del servidor es la que manda.
- **Concurrencia optimista:** opcionalmente se envía `If-Match: <updatedAtUtc de la página>` en ISO-8601.
  - Si la página cambió desde entonces, la respuesta es **409** `Sites.PageVersionConflict`.
  - Una carrera entre dos guardados simultáneos también responde 409, porque `UpdatedAtUtc` es token de concurrencia en EF.
  - Un `If-Match` mal formado responde 400 `Sites.InvalidIfMatch`.
- La respuesta es el `PageDto` actualizado. Su `updatedAtUtc` es el valor que se debe enviar en el siguiente `If-Match`.

### Crear desde Laby AI (`POST /from-ai-proposal`)

Cuerpo: `{ "proposal": <AiSiteDraftProposal revisada>, "siteName": "Patitas", "slug": "patitas" }`. `proposal` tiene la misma forma que devuelve `POST /api/ai/site-drafts` (ver `docs/ai.md`).

- **Solo tras aprobación:** generar la propuesta no guarda nada; este endpoint es el único que crea el sitio, y siempre en **borrador**.
- **Validación:**
  - Entre 1 y 20 páginas y como máximo 30 secciones por página.
  - Solo las 12 `SectionTypes`; un tipo desconocido responde 400 `Sites.InvalidSectionType`.
  - El slug sigue las mismas reglas que en la creación normal: único global y sin nombres reservados.
  - Las cuotas `Websites` y `PagesPerWebsite` se validan y registran igual que al crear un sitio.
- **Páginas:**
  - La primera página es la de inicio.
  - El slug de las demás se normaliza y se hace único dentro del sitio.
  - El SEO de cada página sale de la propuesta; si la página de inicio no trae SEO propio, usa el del sitio.
- **Secciones:**
  - El título y el texto de cada sección se traducen a las props del constructor. Por ejemplo, `hero` usa `headline`/`subheadline`/`ctaText`/`ctaHref` y `services` usa `items[]`.
  - Las props se sanitizan igual que al guardar secciones.
- **Sitio:**
  - La paleta se guarda en `globalStyles` (`primary`, `secondary`, `accent`, `background`, `text`); los colores que no son hex válidos se descartan.
  - El SEO global se guarda en `seo` (`defaultTitle`, `defaultDescription`, `keywords`).
- **Auditoría:** `site.created` con `source=laby-ai`, sin incluir los textos generados.

### Contratos relevantes

- `SectionDto`: `{ id, type, name, order, props, styles, isVisible }`. `props` y `styles` son **objetos JSON**, no cadenas.
- `PageDto`: `{ id, websiteId, title, slug, isHomePage, order, seo…, sections, createdAtUtc, updatedAtUtc }`.
- `WebsiteDto` / `WebsiteListItemDto`: ver `Modules/Sites/Application/Contracts/SiteDtos.cs`.

## Reglas de negocio

- **Slug = subdominio, único en toda la plataforma.**
  - Tiene un índice único global en `Websites.Slug`, y la verificación ignora el filtro de tenant.
  - Formato `^[a-z0-9]+(?:-[a-z0-9]+)*$` de 3 a 63 caracteres.
  - Hay nombres reservados que se rechazan: `www`, `api`, `app`, `admin`, `portal`, `auth`, `mail`, `cdn`, `docs`, `billing`, `buildy` y otros (ver `SlugHelper.ReservedWebsiteSlugs`).
- **Cuotas (`IPlanLimitService`):**
  - Al crear o clonar se valida `Websites` +1 y `PagesPerWebsite` por sitio (`scopeKey = websiteId`). Si se supera, la respuesta es 403 `Sites.PlanLimitExceeded`.
  - Tras guardar se registra el uso. Al eliminar el sitio se libera.
  - El registro de uso no es atómico con el guardado de Sites, porque son DbContexts distintos. Hay que reconciliarlo cuando exista el outbox (Tarea 16).
- **Configuración:** `Api/config/modules/sites.json` (`Sites:BaseDomain`, `BlobContainerName`, MIME y tamaño de medios). Se carga con la menor precedencia, así que appsettings, user-secrets y las variables de entorno la sobrescriben.

## Eventos de dominio y outbox (Tarea 16B)

Se usa el mecanismo de A (`ModuleDbContext` + `EfOutbox` + `OutboxProcessor`), sin cambios en BuildingBlocks.

| Evento | Lo lanza | Handler | Efecto |
|---|---|---|---|
| `SiteCreatedDomainEvent` | `Website.Create` | `SiteLifecycleDomainEventHandler` | Log estructurado (sin efectos externos). |
| `SitePublishedDomainEvent` / `SiteUnpublishedDomainEvent` | `Website.Publish` / `Unpublish` | `SiteLifecycleDomainEventHandler` | Log estructurado. La caché pública se invalida en el caso de uso, después de guardar. |
| `LeadCapturedDomainEvent` | `Lead.Capture` | `LeadCapturedDomainEventHandler` | Encola `LeadCapturedNotificationRequested` en el outbox de Sites, **en la misma transacción** que el lead. |
| `LeadCapturedNotificationRequested` (integración) | outbox | `LeadCapturedNotificationHandler` | `INotificationSender.SendAsync` con tipo `lead.captured`, datos del sitio y campos de contacto (`name`, `email`, `phone`, `message`, máx. 500 caracteres). |

Garantías de la notificación de un lead:

- **El lead no se pierde:** se guarda con el mensaje de outbox en una sola transacción; enviar ocurre después, en segundo plano. Si el envío falla, el outbox reintenta con backoff exponencial y, tras 5 intentos, pasa a `DeadLetter`; el lead sigue guardado.
- **No se duplica:** la entrega del outbox es "al menos una vez". El handler reclama la clave `lead-captured:{eventId}` insertando una fila en `sites.LeadNotifications` dentro de una transacción, envía y solo entonces confirma. Si el envío falla, la transacción se revierte y el reintento vuelve a enviar. Una reentrega posterior (por ejemplo, si el procesador cayó antes de marcar el mensaje o expiró su lease) encuentra el recibo y no envía. Dos entregas concurrentes se serializan sobre la clave primaria.
- La misma clave viaja como `IdempotencyKey` al proveedor. Solo queda una ventana teórica de duplicado: que el envío funcione y falle justo el commit del recibo; ahí la deduplicación depende del proveedor con esa clave.
- `sites.LeadNotifications` no es tenant-owned porque la escribe el procesador, que no tiene tenant; nunca se expone por la API.

La captura pública de leads (endpoint de formularios) es de la Tarea 10.

## Caché del editor (Tarea 14B)

Todo pasa por `ICacheService` (`docs/caching.md`); Sites no accede a Redis. Las claves y los tags están en `Application/Caching/SitesCache.cs`.

| Dato | Clave | Ámbito | Tags | Expira |
|---|---|---|---|---|
| Catálogo de plantillas (`GET /templates`) | `sites:templates:{categoría\|all}` | Global | `sites:templates` | 1 h |
| Configuración y SEO del sitio (`GET /websites/{id}`) | `sites:website:{id}:config` | Tenant | `sites:website:{id}:editor` | 5 min |
| Páginas del sitio (`GET /websites/{id}/pages`) | `sites:website:{id}:pages` | Tenant | `sites:website:{id}:editor` | 5 min |
| Informe SEO (`GET /websites/{id}/seo/report`) | `sites:website:{id}:seo` | Tenant | `sites:website:{id}:editor` | 5 min |
| Página con secciones (`GET /pages/{id}`) | `sites:page:{pageId}` | Tenant | `sites:page:{pageId}` | 5 min |
| Host público y snapshot publicado (Tarea 11) | ver arriba | Global | `sites:hosts`, `sites:website:{id}` | `Sites:PublicCacheSeconds` |

**Invalidación**, siempre después de guardar:

| Operación | Tags eliminados |
|---|---|
| Guardar secciones, `PUT /pages/{id}` | `sites:page:{pageId}` y `sites:website:{id}:editor` |
| Crear página | `sites:website:{id}:editor` |
| `PUT /websites/{id}`, publicar, despublicar, eliminar | `sites:website:{id}:editor` y `sites:page:{pageId}` de cada página (llevan `isPublished`), además de los tags públicos de la Tarea 11 |
| Conectar, verificar o desconectar un dominio | `sites:website:{id}:editor` y los tags públicos |

**Notas:**

- **Aislamiento.** Las entradas de tenant llevan el tenant en la clave y en el tag (lo añade `ICacheService`), así que un tenant nunca lee ni invalida las de otro. Además, las consultas Dapper filtran por `tenantId`, de modo que un "no encontrado" también queda en la caché de cada tenant.
- **El borrador no invalida el sitio público.** Los tags del editor (`...:editor`, `sites:page:*`) son distintos del tag del snapshot (`sites:website:{id}`), así que guardar un borrador no expulsa el sitio publicado.
- **Excepción al ámbito Tenant.** El sitio público se resuelve por host sin usuario, por eso sus entradas son globales (regla 3 de `docs/caching.md`). Las claves usan ids únicos entre tenants y solo devuelven el snapshot publicado.
- **Sin caché, a propósito:**
  - la lista de sitios y el resumen del panel, que cambian con cualquier escritura del tenant;
  - la disponibilidad de slug;
  - los leads.
- **Plantillas.** Solo se cachean el catálogo completo y las categorías con formato de slug (máximo 40 caracteres); otra consulta va directo a la base, para que la query string no haga crecer la caché global. Solo cambian con migraciones (`HasData`). Tras desplegar una migración que las modifique, el catálogo se refresca al expirar (1 h) o con `RemoveByTagAsync("sites:templates")`.
- **Pruebas** (`SitesCacheTests`, con la caché real en memoria):
  - datos frescos tras editar, publicar, despublicar, editar páginas y SEO, cambiar dominios y eliminar;
  - un tenant no recibe ni invalida datos de otro;
  - el catálogo se comparte entre tenants.

## Pendiente (tareas posteriores de B)

- Tarea 10:
  - `GET/POST/DELETE /media`: Blob Storage por `{tenantId}/{websiteId}`, `PlanLimit.StorageMb`, auditoría `media.uploaded`.
  - `GET /leads` y `POST /public/leads`: `LeadsPerMonth`, `LeadCaptured`, `IOutbox`, auditoría `lead.captured`.
  - `GET/PUT /websites/{id}/whatsapp`.
- Tarea 11: hecha (publicación con snapshot, sitio público por host, dominios propios).
- Tarea 12: hecha (SEO por página, advertencias, metadatos, `sitemap.xml` y `robots.txt`).
- Tarea 14B: hecha (caché del editor; ver "Caché del editor").
- Tarea 15B: hecha (ver `docs/sites/security.md`).

## Brechas conocidas con el frontend

El portal sigue usando mocks (`environment.useMocks = true`). Antes de apagarlos hay que alinear varios contratos:

- `updatedAt` frente a `updatedAtUtc`.
- Los listados paginados (`PaginatedResult`) frente a arreglos planos.
- La forma de `WebsiteDto` y de las páginas de plantilla.
- El constructor debe enviar `If-Match` con `updatedAtUtc` y tratar el 409 como conflicto.
