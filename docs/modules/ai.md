# Módulo AI (Laby AI)

**Responsabilidad:** generar una **propuesta** de sitio web (páginas, secciones, textos, SEO y paleta) a partir de la descripción de un negocio, y controlar cuántas generaciones al mes consume cada tenant. La propuesta nunca se guarda ni se publica desde este módulo: el usuario la revisa y, si la aprueba, la crea Sites.

- Código: `src/backend/Modules/AI/{Application,Infrastructure}`. **No tiene `Domain` ni persistencia propia.**
- Endpoints: `src/backend/Api/Endpoints/Ai/AiEndpoints.cs`.
- Contratos de request y respuesta, proveedores y configuración: [../ai.md](../ai.md).

## Entidades

No tiene entidades persistidas. Trabaja con contratos inmutables (`Application/Contracts`):

| Contrato | Descripción |
|---|---|
| `AiSiteDraftRequest` | Lo que describe el usuario sobre su negocio. |
| `AiSiteDraftProposal` | La propuesta: `AiPageProposal` → `AiSectionProposal`, más `AiSeoProposal` y `AiPaletteProposal`. |
| `AiSiteDraftGenerationResult` | Propuesta generada, o `AiGenerationLimit` si se agotó la cuota. |
| `AiUsageSummary` | Uso mensual del tenant y fecha del siguiente reinicio. |
| `SectionTypes` | Tipos de sección que puede proponer, alineados con los de Sites. |

El uso mensual vive en Billing (`billing.Usage`, límite `AiGenerationsPerMonth`).

## Casos de uso

`IAiSiteDraftService`, implementado por `AiSiteDraftService` (Application):

| Método | Qué hace |
|---|---|
| `GenerateAsync` | Comprueba la cuota `AiGenerationsPerMonth`; si cabe, genera con `IAiSiteDraftGenerator`, registra una unidad de uso y audita `ai.draft.generated`. Una generación fallida no se cobra. |
| `GetUsageAsync` | Uso del mes y próximo reinicio. |

Piezas de Infrastructure:

- `AiSiteDraftGenerator` (`IAiSiteDraftGenerator`): llama al proveedor y valida la propuesta con `AiSiteDraftProposalValidator` antes de devolverla.
- `IAiProvider`: frontera con el proveedor de IA. Se elige con `Ai:Provider` (por defecto `fake` → `DeterministicFakeAiProvider`, sin red ni credenciales). Un proveedor nuevo se registra con `AddAiProvider<TProvider>("clave")`; una clave desconocida falla al arrancar.

## Eventos

Ninguno.

## Endpoints

| Método y ruta | Permiso | Nombre |
|---|---|---|
| `POST /api/ai/site-drafts` | `ai.use` | `GenerateAiSiteDraft` |
| `GET /api/ai/usage` | `ai.use` | `GetAiUsage` |

La propuesta aprobada se crea en Sites con `POST /api/sites/from-ai-proposal` ([sites.md](sites.md)).

## Errores

AI no define códigos de error propios:

| Respuesta | Cuándo |
|---|---|
| `400` con detalles de validación | El request no es válido. |
| `429` (problem details con `current` y `maximum`) | Se agotó la cuota mensual de generaciones del plan. |

## Pruebas

`tests/Modules/AI.Tests`.
