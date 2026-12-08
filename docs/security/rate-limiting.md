# Límites de tasa y IP del cliente

El API limita las rutas anónimas por **IP real del cliente**. Las políticas se registran en `Api/Endpoints/Identity/IdentityEndpoints.cs` (`AddRateLimiter`) y se particionan por `HttpContext.Connection.RemoteIpAddress`, que `UseForwardedHeaders` corrige cuando la petición llega por un proxy de confianza (ver `docs/infra/forwarded-headers.md`).

## Políticas

| Política | Rutas | Límite por IP | Al rechazar |
|---|---|---|---|
| `public-site` | Sitio publicado (`/{**path}` por host), incluidos `/robots.txt` y `/sitemap.xml` | `Sites:PublicRequestsPerMinute` por minuto (120 por defecto; 0 lo desactiva), sin cola | 429, `Retry-After: 60`, `Cache-Control: no-store` |
| `sites-public-leads` | Formulario público de leads | 10 por minuto | 429 con `Retry-After` |
| `identity-register` | Registro | 3 por minuto | 429 con `Retry-After` |
| `identity-login` | Login | 5 por minuto | 429 con `Retry-After` |
| `identity-password-reset` | Recuperación de contraseña | 2 por hora | 429 con `Retry-After` |

- Todas son ventanas fijas **por IP** (`RateLimitPartition.GetFixedWindowLimiter`). No se usa `AddFixedWindowLimiter` a secas, porque crearía un único contador para todos los visitantes.
- `public-site` es la clase `PublicSiteRateLimitPolicy` registrada con nombre. Su propio `OnRejected` añade `no-store` para que una CDN no guarde el 429.
- Health checks y endpoints autenticados no llevan estas políticas.
- Los contadores viven en memoria de cada instancia: con N réplicas, el límite efectivo es hasta N veces el configurado.

## Por qué importa la IP de confianza

Detrás de Azure Front Door, `RemoteIpAddress` es la IP del edge. Sin `ForwardedHeaders`, todos los visitantes compartirían un contador. Si en cambio se confiara en `X-Forwarded-For` de cualquier origen, un atacante podría mandar una IP distinta en cada petición y saltarse el límite. Por eso la cabecera solo se lee cuando el par directo está en `ForwardedHeaders:KnownNetworks` o `KnownProxies`.

## Pruebas

- `tests/Api.Tests/Sites/PublicSiteForwardedRateLimitTests` arranca el `Program` real con `WebApplicationFactory`:
  - desde un proxy de confianza, dos IP distintas en `X-Forwarded-For` tienen contadores separados;
  - desde un origen que no es de confianza, `X-Forwarded-For` se ignora;
  - al superar el límite responde 429 con `Retry-After` y `no-store`, también en `/robots.txt` y `/sitemap.xml`.
  - `/health` y `/alive` no están sujetos a `public-site`, aunque el cliente haya agotado su ventana.
- `tests/Api.Tests/Sites/PublicSiteRateLimitPolicyTests` cubre la partición y el valor 0.

Prueba manual (Development, loopback es de confianza):

```bash
for i in $(seq 1 130); do
  curl -s -o /dev/null -w "%{http_code}\n" -H "Host: <slug>.buildy.local" -H "X-Forwarded-For: 1.2.3.4" http://localhost:<puerto>/
done | sort | uniq -c   # 120 respuestas 200/404 y luego 429
```
