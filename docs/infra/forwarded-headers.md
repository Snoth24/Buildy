# Cabeceras reenviadas (ForwardedHeaders)

El API llama a `app.UseForwardedHeaders()` antes que cualquier otro middleware. Así el límite de tasa, la autenticación, la redirección HTTPS y los logs ven la IP, el esquema y el host reales del cliente. La configuración está en `Api/Middleware/ForwardedHeadersSetup.cs`.

## Configuración

| Clave | Tipo | Valor por defecto | Uso |
|---|---|---|---|
| `ForwardedHeaders:KnownNetworks` | lista de CIDR | vacía (solo loopback) | Rangos de los proxies de confianza |
| `ForwardedHeaders:KnownProxies` | lista de IP | vacía (solo loopback) | Proxies de confianza sueltos |
| `ForwardedHeaders:ForwardLimit` | entero | 1 | Proxies en la cadena |

- Se procesan `X-Forwarded-For`, `X-Forwarded-Proto` y `X-Forwarded-Host`.
- Las cabeceras solo se aplican si el par directo de la conexión está en esas listas. Loopback siempre es de confianza (valor por defecto de ASP.NET), lo que basta en desarrollo.
- Un CIDR o una IP mal escritos detienen el arranque: un error de tipeo no debe dejar el API sin proxies de confianza en silencio.
- Como variables de entorno: `ForwardedHeaders__KnownNetworks__0=10.0.0.0/16`, `ForwardedHeaders__KnownNetworks__1=...`.

## Valores por entorno

| Entorno | Qué poner |
|---|---|
| Desarrollo local / Aspire | Nada: loopback ya es de confianza. |
| Azure (Front Door → Container Apps / App Service) | El rango de la subred o del ingress que conecta directamente con el API. Si el API recibe tráfico directo de Front Door, los rangos del service tag `AzureFrontDoor.Backend` para esa región. Además, restringir la entrada del API a Front Door (access restrictions o NSG con el service tag y validación de `X-Azure-FDID`). |
| Con más de un proxy en cadena (Front Door → Application Gateway → API) | `ForwardLimit` igual al número de saltos y los rangos de cada salto. |

Los rangos del service tag cambian: tómalos de la descarga semanal de *Azure IP Ranges and Service Tags* o del pipeline de infraestructura, nunca a mano en el código.

## Si no se configura

Fuera de loopback, `X-Forwarded-*` se ignora: el API ve la IP del edge y todos los visitantes comparten el contador de `public-site`. El fallo es seguro (no se puede falsear la IP), pero el límite se vuelve global. Si eso pasa, se puede subir `Sites:PublicRequestsPerMinute` o ponerlo en 0 mientras se configuran los rangos. **Nunca** se debe confiar en todas las redes (`0.0.0.0/0`).

Ver también `docs/security/rate-limiting.md`.
