# Seguridad de Sites (Tarea 15B)

Este documento describe cómo Sites trata el contenido de los usuarios, sus entradas, la política CSRF y la exposición pública. Cubre el módulo `Modules/Sites`, `Api/Endpoints/Sites` y el portal (`src/frontend`).

## 1. Contenido de usuario (XSS)

El contenido se guarda como **datos, nunca como HTML**. Hay tres capas, y cada una basta por sí sola para los vectores conocidos.

| Capa | Dónde | Qué hace |
|---|---|---|
| Servidor, al guardar | `SectionContentSanitizer` | Ver los detalles abajo. |
| Render publicado | `PublishedSiteRenderer` | Ver los detalles abajo. |
| Portal (vista previa y builder) | `section-renderer.component.ts` y `core/utils/sanitizer.util.ts` | Ver los detalles abajo. |

**Servidor, al guardar** (`SectionContentSanitizer`):

- Props y estilos deben ser objetos JSON de hasta 64 KB y 8 niveles.
- En cada texto se quitan las etiquetas y los bloques `<script>`, y se vacían los valores con esquema `javascript:`, `vbscript:` o `data:`, aunque traigan espacios o caracteres de control intercalados.
- Las claves de URL (nombres terminados en `href`, `url`, `link`, `image` o `src`) deben cumplir `SafeUrls`; si no, quedan vacías.
- En estilos se descartan los valores con `url(`, `expression(`, `;` o `@import`.

**Render publicado** (`PublishedSiteRenderer`):

- Todo texto y atributo pasa por `HtmlEncoder`.
- Las URL pasan por `SafeUrls` y las imágenes solo admiten `https` o rutas del sitio.
- Los colores deben ser hexadecimales, los espaciados siguen un patrón fijo y `text-align` acepta una lista cerrada.
- No hay `<script>` ni manejadores de eventos (se quitó el `onsubmit` del formulario).
- **CSP:** `default-src 'none'; img-src 'self' https: data:; style-src 'unsafe-inline'; base-uri 'none'; form-action 'self'; frame-ancestors 'self'`. Sin `script-src`, el navegador no ejecuta ningún script.

**Portal:**

- No usa `innerHTML` ni `bypassSecurityTrust*`; todo se renderiza con interpolación de Angular.
- Las URL pasan por `sanitizeSafeUrl`, con la misma política que el servidor.
- Los colores y el padding pasan por `sanitizeColor` y `sanitizeSpacing`.

**Política de URL** (`SafeUrls`, replicada en `sanitizeSafeUrl`):

- **Se permiten:** `http`, `https`, `mailto`, `tel`, `#ancla`, `/ruta` y rutas relativas (`contacto`).
- **Se rechazan:**
  - las URL de protocolo relativo (`//host`);
  - las que contienen barra invertida;
  - las de más de 2048 caracteres;
  - cualquier otro esquema.
- Antes de evaluar la URL se eliminan los espacios y los caracteres de control.

**También se sanitizan los textos planos:**

- nombre y descripción del sitio;
- título y descripción de página;
- título, descripción y palabras clave SEO;
- `SeoJson`, `SettingsJson` y `GlobalStylesJson` de `PUT /websites/{id}`, con las mismas reglas que las secciones. Un JSON que no es objeto devuelve 400.

## 2. Validación de entradas

- **Solicitudes** con `DataAnnotations` (`AddValidation()`):
  - longitudes de nombre, slug, descripción y SEO;
  - los JSON de `UpdateWebsiteRequest` admiten hasta 64 KB;
  - el tipo de sección admite hasta 40 caracteres.
- **Casos de uso:**
  - slugs normalizados y reservados;
  - hasta 100 secciones por página;
  - tipos de sección de una lista cerrada;
  - límites de SEO (`SeoRules`);
  - imagen social `https` o ruta del sitio;
  - dominios propios validados como nombres DNS;
  - `If-Match` con formato de fecha.
- **Rutas:** solo aceptan `Guid` (`{id:guid}`).

## 3. Uploads

`MediaUploadValidator` (`Application/Content`) queda listo para el endpoint de medios de la Tarea 10. No confía en nada de lo que declare el cliente:

- **Tamaño:** de 1 byte a `Sites:MaxMediaFileSizeBytes` (5 MB).
- **Tipo:** se detecta por la firma del archivo (JPEG, PNG, GIF, WebP) y debe estar en `Sites:AllowedMediaMimeTypes`. SVG, HTML y cualquier otro tipo se rechazan, porque un SVG puede llevar script.
- **Coherencia:** el `Content-Type` declarado y la extensión deben coincidir con lo detectado.
- **Nombre en el almacenamiento:** se genera en el servidor (`{guid}.{ext}`). El nombre original solo se guarda como texto, con `SafeDisplayName`: sin ruta, sin etiquetas, sin caracteres de control y con un máximo de 200 caracteres.

Uso previsto en la Tarea 10:

1. Leer los primeros `HeaderLength` bytes.
2. Llamar a `Validate`.
3. Subir el blob con el `ContentType` detectado y `Content-Disposition: inline`.

## 4. CSRF (`docs/api/auth-flow.md`)

La política de la plataforma es la siguiente:

- La API se autentica **solo** con el JWT en la cabecera `Authorization: Bearer`. `AddJwtBearer` no lee cookies.
- La única cookie, `buildy.refresh`, es `HttpOnly`, `SameSite=Strict`, `Secure` fuera de Development y limitada a `/api/auth`.

**Aplicación en Sites:**

- **Todos los endpoints `/api/sites/*` exigen el bearer** (`RequirePermission`). Un sitio de terceros no puede hacer que el navegador lo adjunte, así que no hay credencial ambiental que explotar. Por eso no se usan tokens antiforgery.
- **Ningún endpoint de Sites lee cookies** ni acepta `multipart/form-data` o `x-www-form-urlencoded` con `[FromForm]`. Los cuerpos son JSON y los navegadores no pueden enviar JSON entre orígenes sin preflight CORS. Si la Tarea 10 añade `[FromForm]` para medios, ese endpoint seguirá exigiendo el bearer; no debe usar `DisableAntiforgery()` sin esa garantía.
- **Las rutas públicas no cambian estado:** el sitio publicado solo responde a GET y HEAD. El formulario público de leads (Tarea 10) será anónimo y sin cookies, así que su riesgo no es CSRF sino el abuso (sección 5).
- **Regla para cambios futuros:** nunca autenticar `/api/sites` con cookies. Si algún día se hace, habrá que añadir antiforgery (`AddAntiforgery` y validación del token) en los endpoints que cambian estado.

## 5. Endpoints públicos (abuso)

**Sitio publicado** (`/{**path}` por host):

- Solo GET y HEAD, sin autenticación, y solo sirve el snapshot publicado.
- Antes de consultar nada, responde 404 si el host no es un nombre DNS (`a-z`, `0-9`, `.`, `-`) o si la ruta pasa de 1024 caracteres. Así el tráfico basura no llega a la base ni llena la caché global de hosts.
- **Límite de tasa por IP** (`PublicSiteRateLimitPolicy`):
  - ventana fija de un minuto, con `Sites:PublicRequestsPerMinute` solicitudes (120 por defecto; 0 lo desactiva). Es la política con nombre `public-site`;
  - al rechazar responde 429 con `Retry-After: 60`.
  - Detrás de un edge, la IP del cliente sale de `X-Forwarded-For` solo si el proxy está en `ForwardedHeaders:KnownNetworks` (ver `docs/infra/forwarded-headers.md` y `docs/security/rate-limiting.md`).
- **Cabeceras:** CSP propia, `X-Content-Type-Options: nosniff`, `Referrer-Policy` y `Cache-Control` público solo para respuestas 200.

**Formulario de leads** (Tarea 10). Pendiente, con estos requisitos:

- límite de tasa por IP y por sitio;
- `LeadsPerMonth`;
- campo trampa (honeypot);
- tamaños máximos por campo;
- sanitización con `SanitizeText`;
- notificación por outbox, ya hecha en la 16B.

## 6. Persistencia

`SitesDbContext` recibe `DbContextOptions<SitesDbContext>`. Con varios contextos registrados, el servicio no genérico `DbContextOptions` resuelve al último contexto registrado; es el fallo que hoy impide arrancar Identity en dev. Los contextos de prueba usan el constructor protegido.

## 7. Pruebas

- **`SitesSecurityTests`:**
  - URL permitidas y rechazadas en props;
  - texto sin marcado;
  - JSON de sitio y textos de página sanitizados;
  - render publicado contra una lista de vectores XSS (sin `<script>`, sin manejadores de eventos en etiquetas, sin `javascript:` ni `data:` en `href` o `src`, sin `url(`);
  - CSP;
  - host y ruta inválidos sin consulta;
  - uploads por firma;
  - nombre de archivo;
  - contexto con opciones tipadas.
- **`PublicSiteRateLimitPolicyTests`** (Api.Tests): ventana por IP, desactivado con 0, y 429 con `Retry-After`.
- **Portal:** `sanitizer.util.spec.ts` (esquemas ofuscados, `//host`, barra invertida, colores y espaciados).
