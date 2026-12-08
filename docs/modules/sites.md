# Módulo Sites

**Responsabilidad:** sitios web de cada tenant: creación (en blanco, desde plantilla, duplicando o desde una propuesta de Laby AI), páginas y secciones del editor, SEO, publicación como snapshot, dominios propios, medios, formularios con captura de leads y botón de WhatsApp. También sirve el **sitio público** por host a visitantes anónimos.

- Código: `src/backend/Modules/Sites/{Domain,Application,Infrastructure}`.
- Endpoints: `src/backend/Api/Endpoints/Sites/` (`SitesEndpoints.cs`, `SitesEngagementEndpoints.cs`, `PublicSiteEndpoints.cs`).
- Esquema: `sites`.
- Contratos, reglas de negocio y ejemplos: [../sites/api.md](../sites/api.md). Seguridad: [../sites/security.md](../sites/security.md). Caché: [../caching.md](../caching.md) ("Guía para Sites"). Estado y fallos conocidos: [../sites/status.md](../sites/status.md).

## Entidades

| Entidad | Ámbito | Descripción |
|---|---|---|
| `Website` (agregado) | Tenant | Sitio: nombre, `Slug` (subdominio, único entre todos los tenants), SEO, ajustes, estilos, configuración de WhatsApp, `WebsiteStatus` (`Draft`, `Published`, `Unpublished`, `Archived`), snapshot publicado y dominio propio (`DomainStatus`, `SslStatus`). Lanza los eventos de dominio. |
| `Page` | Tenant | Página del sitio: título, slug único en el sitio, SEO (incluida la imagen social `OgImageUrl`). Su `UpdatedAtUtc` sirve de versión para la concurrencia optimista al guardar secciones. |
| `Section` | Tenant | Bloque de una página, de un tipo de `SectionTypes` (`hero`, `about`, `services`, `gallery`, `testimonials`, `contact`, `form`, `cta`, `whatsapp`, `text`, `image`, `footer`) con `PropsJson` sanitizado. Máximo 100 por página. |
| `Component` | Tenant | Componente reutilizable del editor. |
| `Template` | Global | Plantilla del catálogo, sembrada en la migración. |
| `MediaFile` | Tenant | Imagen subida: tipo detectado por firma, tamaño, ruta del blob y URL. Asociada a un sitio o a la biblioteca (`WebsiteId` nulo). |
| `Lead` | Tenant | Envío de un formulario publicado, con `LeadSource` y `LeadStatus`. |
| `LeadNotificationReceipt` | — | Recibo de idempotencia de la notificación de un lead (`sites.LeadNotifications`). |

El snapshot publicado (`PublishedSiteSnapshot`, en Application) es el JSON congelado al publicar: el sitio público lo sirve hasta la siguiente publicación, aunque se edite el borrador.

## Casos de uso

Un handler por caso de uso (`Application/UseCases`), sobre `ICommandHandler`/`IQueryHandler`:

| Área | Comandos | Consultas |
|---|---|---|
| Sitios (`Websites/`) | `CreateWebsiteHandler`, `CreateWebsiteFromAiProposalHandler`, `DuplicateWebsiteHandler`, `UpdateWebsiteHandler`, `DeleteWebsiteHandler`, `PublishWebsiteHandler`, `UnpublishWebsiteHandler` | `GetWebsitesHandler`, `GetWebsiteByIdHandler`, `CheckSlugAvailabilityHandler`, `GetDashboardStatsHandler`, `GetTemplateCatalogHandler` |
| Páginas y SEO (`Pages/`) | `CreatePageHandler`, `SavePageSectionsHandler`, `UpdatePageHandler` | `GetWebsitePagesHandler`, `GetPageByIdHandler`, `GetSeoReportHandler` |
| Dominios (`Domains/`) | `ConnectCustomDomainHandler`, `VerifyCustomDomainHandler`, `DisconnectCustomDomainHandler` | — |
| Medios (`Engagement/MediaUseCases.cs`) | `UploadMediaFileHandler`, `DeleteMediaFileHandler` | `GetMediaFilesHandler` |
| Formularios, leads y WhatsApp (`Engagement/LeadAndWebsiteSettingsUseCases.cs`) | `CapturePublicLeadHandler`, `UpdateWhatsAppConfigHandler` | `GetWebsiteFormsHandler`, `GetLeadsHandler`, `GetLeadByIdHandler`, `GetWhatsAppConfigHandler` |
| Sitio público (`PublicSite/`) | — | `GetPublicPageHandler` (páginas, `/sitemap.xml` y `/robots.txt`) y `GetPublicMediaHandler` (imágenes; en el host de un sitio, solo las de su tenant). Ambos comparten `PublicSiteLookup`. |

Las referencias a medios en contenido del usuario se validan con `MediaReferences`: secciones, SEO de página, SEO y ajustes del sitio, y propuestas de Laby AI solo pueden apuntar a medios del propio tenant.

Dependencias de otros módulos, siempre por contratos de BuildingBlocks:

- **Cuotas** con `IPlanLimitService` (Billing): `Websites` y `PagesPerWebsite` (scoped por sitio) a través de `SitePlanLimits`, más `CustomDomains`, `StorageMb` y `LeadsPerMonth`. Si Billing no está registrado, se usa `UnlimitedPlanLimitFallback`.
- **Caché** con `ICacheService`, **auditoría** con `IAuditLogger` y **blobs** con `ISitesBlobStorage`.

## Eventos

De dominio (`Domain/Events`), lanzados por `Website` y `Lead`:

| Evento | Handler | Efecto |
|---|---|---|
| `SiteCreatedDomainEvent` | `SiteLifecycleDomainEventHandler` | Log estructurado. |
| `SiteDuplicatedDomainEvent` | `SiteLifecycleDomainEventHandler` | Log estructurado. |
| `SitePublishedDomainEvent` | `SiteLifecycleDomainEventHandler` | Log estructurado. |
| `SiteUnpublishedDomainEvent` | `SiteLifecycleDomainEventHandler` | Log estructurado. |
| `LeadCapturedDomainEvent` | `LeadCapturedDomainEventHandler` | Encola `LeadCapturedNotificationRequested` en el outbox, en la misma transacción que el lead. |

De integración (`Application/Events`):

| Evento | Handler | Efecto |
|---|---|---|
| `LeadCapturedNotificationRequested` | `LeadCapturedNotificationHandler` | Envía la notificación con `INotificationSender`, una sola vez gracias a `LeadNotificationReceipt`. |

El outbox lo procesa `OutboxBackgroundService<SitesDbContext>`. Ver [../Architecture/modular-monolith.md](../Architecture/modular-monolith.md#eventos-y-outbox).

## Endpoints

Todas las rutas de `/api/sites` exigen autenticación salvo las marcadas como públicas.

| Método y ruta | Permiso | Nombre |
|---|---|---|
| `GET /api/sites/templates` | `sites.read` | `GetSiteTemplates` |
| `GET /api/sites/dashboard/stats` | `sites.read` | `GetSitesDashboardStats` |
| `GET /api/sites/websites` | `sites.read` | `ListWebsites` |
| `GET /api/sites/websites/check-slug` | `sites.read` | `CheckWebsiteSlug` |
| `GET /api/sites/websites/{id}` | `sites.read` | `GetWebsiteById` |
| `POST /api/sites/websites` | `sites.write` | `CreateWebsite` |
| `PUT /api/sites/websites/{id}` | `sites.write` | `UpdateWebsite` |
| `POST /api/sites/websites/{id}/clone` | `sites.write` | `DuplicateWebsite` |
| `POST /api/sites/from-ai-proposal` | `sites.write` | `CreateWebsiteFromAiProposal` |
| `DELETE /api/sites/websites/{id}` | `sites.delete` | `DeleteWebsite` |
| `POST /api/sites/websites/{id}/publish` | `sites.publish` | `PublishWebsite` |
| `POST /api/sites/websites/{id}/unpublish` | `sites.publish` | `UnpublishWebsite` |
| `POST /api/sites/websites/{id}/domains/connect` | `domains.manage` | `ConnectCustomDomain` |
| `POST /api/sites/websites/{id}/domains/verify` | `domains.manage` | `VerifyCustomDomain` |
| `DELETE /api/sites/websites/{id}/domains` | `domains.manage` | `DisconnectCustomDomain` |
| `GET /api/sites/websites/{id}/pages` | `sites.read` | `GetWebsitePages` |
| `POST /api/sites/websites/{id}/pages` | `sites.write` | `CreateWebsitePage` |
| `GET /api/sites/pages/{pageId}` | `sites.read` | `GetPageById` |
| `PUT /api/sites/pages/{pageId}` | `sites.write` | `UpdatePage` |
| `PUT /api/sites/pages/{pageId}/sections` | `sites.write` | `SavePageSections` |
| `GET /api/sites/websites/{id}/seo/report` | `sites.read` | `GetSeoReport` |
| `GET /api/sites/media` | `media.manage` | `ListSiteMedia` |
| `POST /api/sites/media` | `media.manage` | `UploadSiteMedia` |
| `DELETE /api/sites/media/{id}` | `media.manage` | `DeleteSiteMedia` |
| `GET /api/sites/media/{id}/content` | `media.manage` | `ReadSiteMedia` |
| `GET /api/sites/forms` | `sites.read` | `ListSiteForms` |
| `GET /api/sites/leads` | `leads.read` | `ListSiteLeads` |
| `GET /api/sites/leads/{id}` | `leads.read` | `GetSiteLead` |
| `GET /api/sites/websites/{id}/whatsapp` | `sites.read` | `GetWebsiteWhatsAppConfig` |
| `PUT /api/sites/websites/{id}/whatsapp` | `sites.write` | `UpdateWebsiteWhatsAppConfig` |
| `POST /api/sites/public/leads` | **Público**, política `sites-public-leads` | `CapturePublicSiteLead` |
| `GET /api/sites/public/media/{id}` | **Público** | `ReadPublicSiteMedia` |
| `GET`/`HEAD /{**path}` (cualquier host de sitio) | **Público**, política `public-site` | `PublicSite` |

La última ruta es el sitio publicado: resuelve el host a un sitio (`{slug}.{Sites:BaseDomain}` o dominio propio verificado) y devuelve la página, `/sitemap.xml` o `/robots.txt`. Una ruta bajo `/api` que no exista responde 404 y no se trata como página. Límite y cabeceras: [../security/rate-limiting.md](../security/rate-limiting.md) y [../caching.md](../caching.md#regla-del-edge-front-door).

## Errores

`Domain/Errors/SiteErrors.cs` (todos con prefijo `Sites.`):

| Código | Cuándo |
|---|---|
| `TenantRequired` | No hay tenant resuelto. |
| `WebsiteNotFound` / `PageNotFound` / `TemplateNotFound` / `MediaFileNotFound` / `LeadNotFound` | El recurso no existe **o es de otro tenant** (no se distingue). |
| `InvalidSlug` | El subdominio no tiene 3–63 caracteres en minúscula, dígitos o guiones. |
| `SlugAlreadyInUse` | El subdominio ya lo usa otro sitio, de cualquier tenant. |
| `PageSlugAlreadyInUse` | Otra página del sitio ya usa ese slug. |
| `CannotPublishWithoutPages` | Se intenta publicar un sitio sin páginas. |
| `InvalidSectionType` / `InvalidSectionContent` / `TooManySections` | Tipo de sección no soportado, props o estilos que no son objetos JSON válidos, o más de 100 secciones. |
| `InvalidFormDefinition` | El formulario no tiene hasta 20 campos únicos con tipo y nombre válidos. |
| `PageVersionConflict` | Otra sesión guardó la página antes (concurrencia optimista). |
| `InvalidLeadSubmission` | Los valores no cuadran con el formulario publicado. |
| `InvalidMediaFile` | No es una imagen soportada por firma, o excede el tamaño. |
| `InvalidMediaReference` | Una imagen apunta a un medio que no es del tenant o no existe (corrección B2-1). |
| `InvalidCustomDomain` / `CustomDomainAlreadyInUse` / `WebsiteAlreadyHasCustomDomain` / `CustomDomainNotConnected` | Errores de dominio propio. |
| `PlanLimitExceeded` | Se agotó una cuota del plan; el mensaje indica cuál. |
| `Validation` | Validación con mensaje específico (p. ej. WhatsApp). |

## Pruebas

- `tests/Modules/Sites.Persistence.Tests`: dominio, casos de uso, aislamiento por tenant, caché, publicación, SEO, seguridad, eventos y outbox (SQLite) y T10 (`SitesT10EngagementTests`).
- `tests/Api.Tests/Sites`: límite `public-site` y cabeceras reenviadas.
- `tests/e2e`: flujo de activación (crear y publicar en menos de 5 minutos) con Playwright.
