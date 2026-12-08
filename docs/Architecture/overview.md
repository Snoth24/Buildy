# Arquitectura de Buildy: visión general

Buildy es una plataforma SaaS multi-tenant para crear y publicar sitios web, con ayuda de IA (Laby AI) y planes de pago. Este documento muestra las piezas y cómo se conectan. Los detalles están en:

- [modular-monolith.md](modular-monolith.md): capas, dependencias permitidas, eventos y outbox;
- [multi-tenancy.md](multi-tenancy.md): cómo se aísla cada tenant;
- [../modules/](../modules/): un documento por módulo (AI, Billing, Identity, Sites).

## Contexto

```mermaid
flowchart LR
    owner["Dueño o editor del sitio<br/>(usuario de un tenant)"]
    visitor["Visitante del sitio publicado<br/>(anónimo)"]
    buildy["Buildy<br/>(portal + API)"]
    dns["DNS del dominio propio<br/>(registro TXT)"]
    smtp["Servidor SMTP<br/>(recuperación de contraseña)"]

    owner -- "crea, edita y publica sitios" --> buildy
    visitor -- "ve páginas y envía formularios" --> buildy
    buildy -- "verifica el dominio" --> dns
    buildy -- "envía correos" --> smtp
```

- El **dueño** trabaja en el portal Angular, autenticado con JWT; cada token lleva el claim `tenant_id`.
- El **visitante** llega al sitio publicado por su host: un subdominio `{slug}.{Sites:BaseDomain}` o un dominio propio verificado. Lo sirve el mismo API, sin autenticación.
- Los pagos usan hoy un proveedor manual (`ManualPaymentProvider`); no hay pasarela externa.
- La IA usa hoy un proveedor determinista de pruebas (`DeterministicFakeAiProvider`, `Ai:Provider = fake`); no hay un proveedor externo registrado.

## Contenedores

Así se levanta en local con .NET Aspire (`src/backend/AppHost/Program.cs`):

```mermaid
flowchart TB
    subgraph aspire["AppHost (.NET Aspire)"]
        frontend["frontend<br/>Angular, buildy-portal<br/>:4200"]
        api["api<br/>Buildy.Api (ASP.NET Core)<br/>/health"]
        sql[("sqlserver / buildydb<br/>SQL Server")]
        redis[("redis<br/>+ Redis Commander :8081")]
        blobs[("storage / blobs<br/>Azure Storage (emulador)")]
    end

    browser["Navegador"] --> frontend
    browser -- "sitio público por host" --> api
    frontend -- "NG_APP_API_URL / BUILDY_API_URL" --> api
    api -- "EF Core (escritura) y Dapper (lectura)" --> sql
    api -- "HybridCache L2 + canal de invalidación" --> redis
    api -- "medios de Sites" --> blobs
```

| Recurso | Qué es | Notas |
|---|---|---|
| `frontend` | Portal Angular (`src/frontend/buildy-portal`) | `AddJavaScriptApp(..., "start:local")`. Espera al API. |
| `api` | `src/backend/Api`: un solo proceso con los 4 módulos | Health check HTTP en `/health`. Recibe `Sites__BaseDomain` (por defecto `buildy.localhost`). |
| `sqlserver` / `buildydb` | Una base de datos, un esquema por módulo | `identity`, `billing`, `sites` (más `platform.FeatureFlags`). Volumen persistente. |
| `redis` | Segundo nivel de caché e invalidación entre instancias | Solo se usa si el flag `RedisCacheEnabled` está activo. Ver [../caching.md](../caching.md). |
| `storage` / `blobs` | Blob Storage (Azurite en local) | Imágenes subidas en Sites. |

En Azure, el despliegue previsto (tarea A4, aún pendiente) pone el API detrás de Front Door. El API ya está preparado para leer la IP real del cliente: ver [../infra/forwarded-headers.md](../infra/forwarded-headers.md).

## Dentro del API

```mermaid
flowchart TB
    subgraph api["Buildy.Api"]
        pipeline["Pipeline HTTP<br/>ForwardedHeaders → HSTS/HTTPS → cabeceras de seguridad<br/>→ logging → rate limiter → autenticación → autorización"]
        endpoints["Endpoints (minimal API)<br/>Api/Endpoints/{Ai,Billing,Identity,Sites}"]
        subgraph modules["Módulos"]
            identity["Identity"]
            billing["Billing"]
            sites["Sites"]
            ai["AI"]
        end
        bb["BuildingBlocks<br/>SharedKernel · Domain · Application · Infrastructure · Caching"]
    end

    pipeline --> endpoints --> modules
    modules --> bb
```

- Los endpoints viven en el API, no en los módulos: `MapIdentityEndpoints`, `MapBillingEndpoints`, `MapSitesEndpoints` (que también registra `MapSitesEngagementEndpoints` y `MapPublicSiteEndpoints`) y `MapAiEndpoints`.
- Cada módulo se registra con su `Add{Módulo}Infrastructure` en `Program.cs`, en este orden: Identity, Billing, Sites, AI.
- La comunicación entre módulos es por contratos de BuildingBlocks, nunca por referencia directa. Ver [modular-monolith.md](modular-monolith.md).

## Flujo principal: crear y publicar

```mermaid
sequenceDiagram
    actor U as Dueño
    participant P as Portal
    participant A as API
    participant AI as AI
    participant S as Sites
    participant B as Billing

    U->>P: Registro e inicio de sesión
    P->>A: POST /api/auth/register
    A-->>P: JWT con tenant_id
    U->>P: Describe su negocio
    P->>A: POST /api/ai/site-drafts
    A->>B: IPlanLimitService (AiGenerationsPerMonth)
    A->>AI: genera la propuesta (no se guarda)
    U->>P: Revisa y aprueba
    P->>A: POST /api/sites/from-ai-proposal
    A->>B: cuotas Websites y PagesPerWebsite
    A->>S: crea el sitio en borrador
    U->>P: Edita secciones y publica
    P->>A: POST /api/sites/websites/{id}/publish
    A->>S: congela el snapshot publicado
    Note over A: el visitante ya ve el sitio en {slug}.{BaseDomain}
```

El objetivo del MVP es completar este flujo en menos de 5 minutos ([../mvp-scope.md](../mvp-scope.md)); lo cubre la prueba e2e de `tests/e2e`.

## Futuro

Hoy existen solo cuatro módulos: **AI, Billing, Identity y Sites**. Los siguientes aparecen en la hoja de ruta y en `gestion/impl-docs.txt`, pero **no tienen código**: CRM, Commerce, ERP, Analytics y Automation. Cuando se creen, seguirán las mismas reglas de [modular-monolith.md](modular-monolith.md) (proyectos Domain/Application/Infrastructure propios, esquema propio en la base y comunicación por contratos y eventos).
