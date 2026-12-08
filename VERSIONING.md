# Estrategia de Versionado

## Semantic Versioning (SemVer 2.0.0)

Buildy sigue **SemVer estricto**: `MAJOR.MINOR.PATCH[-PRERELEASE][+BUILD]`

| Componente | Cuándo incrementar | Ejemplo |
|------------|-------------------|---------|
| **MAJOR** | Cambios incompatibles en API pública (breaking changes) | `1.0.0` → `2.0.0` |
| **MINOR** | Nueva funcionalidad compatible hacia atrás | `1.0.0` → `1.1.0` |
| **PATCH** | Corrección de bug compatible hacia atrás | `1.0.0` → `1.0.1` |
| **PRERELEASE** | Versiones inestables (alpha, beta, rc) | `1.1.0-beta.2` |
| **BUILD** | Metadatos de build (commit hash, fecha) | `1.0.0+20261206.abc123` |

---

## Ramas y Versiones

| Rama | Versión | Descripción |
|------|---------|-------------|
| `main` | `vX.Y.Z` (estable) | Tags de release oficiales; protegida |
| `dev` | `vX.Y.Z-dev.N` (pre-release) | Nightly / integra PRs; próxima minor/patch |
| `release/X.Y` | `vX.Y.Z-rc.N` | Estabilización pre-release; solo fixes |
| `hotfix/X.Y.Z` | `vX.Y.Z+1` | Parche crítico sobre tag en `main` |

---

## Ciclo de Release

```
┌─────────────┐     PRs      ┌─────────────┐     Tag      ┌─────────────┐
│   feature   │ ──────────►  │     dev     │ ──────────►  │    main     │
│  (feat/*)   │   (squash)   │ (nightly)   │  (release)   │  (stable)   │
└─────────────┘              └─────────────┘              └─────────────┘
                                  │                          ▲
                                  │ hotfix                   │ backport
                                  ▼                          │
                            ┌─────────────┐                  │
                            │  hotfix/*   │ ─────────────────┘
                            │ (from tag)  │
                            └─────────────┘
```

### Frecuencia

- **Patch**: Según necesidad (bugs críticos → inmediata; resto → semanal)
- **Minor**: Cada 2-4 semanas (sprint boundary)
- **Major**: Cuando la arquitectura lo requiera (planificado, comunicado con 3 meses)

---

## Políticas de Compatibilidad

### API Pública (Backend)

- **Contratos**: DTOs, endpoints, MediatR requests, Integration Events
- **Breaking change** = remover/renombrar campos obligatorios, cambiar tipos, remover endpoints, cambiar códigos de error
- **No breaking** = añadir campos opcionales, nuevos endpoints, nuevos eventos, nuevos valores de enum (si consumidor usa `default`)

### Frontend (Angular)

- **Componentes de diseño**: Cambios en `@Input`/`@Output` = breaking
- **Tokens de tema / CSS variables**: Cambios = breaking (afecta consumidores)
- **Rutas públicas**: Cambios en paths = breaking (SEO, bookmarks)

### Base de Datos

- **Migraciones**: Solo aditivas (nuevas tablas, columnas nullable, índices)
- **Columnas NOT NULL** = requieren migración en 2 pasos (add nullable → backfill → alter)
- **Drops** = solo en MAJOR con plan de migración documentado

---

## Versionado de Módulos (NuGet / npm)

Cada módulo público publica su propio paquete con versionado **independiente pero alineado**:

| Paquete | Versionado |
|---------|------------|
| `Buildy.Modules.Sites` | `1.3.0` (aligned with platform minor) |
| `Buildy.Modules.Billing` | `1.3.0` |
| `Buildy.Modules.Identity` | `1.3.0` |
| `@buildy/portal` (npm) | `1.3.0` |
| `Buildy.BuildingBlocks` | `1.3.0` |

> **Regla**: Los módulos internos (Analytics, Automation, Commerce, CRM, ERP, AI) no publican paquetes hasta que salgan de "esqueleto".

---

## Soporte LTS (Long Term Support)

| Versión | Tipo | Soporte Activo | Soporte Seguridad | Fin de Vida |
|---------|------|----------------|-------------------|-------------|
| `v1.x` | LTS | 18 meses | 24 meses | 2028-06 |
| `v2.x` | LTS | 18 meses | 24 meses | TBD |
| `v0.x` (actual) | Pre-1.0 | **Sin garantías** | Best-effort | N/A |

> Antes de `v1.0.0` (GA), la API puede cambiar sin aviso. Los consumidores deben fijar versión exacta (`1.0.0-beta.3`, no `^1.0.0`).

---

## Convenciones de Tags Git

```bash
# Release estable
git tag -a v1.2.0 -m "Release v1.2.0"

# Pre-release
git tag -a v1.3.0-beta.1 -m "Beta 1 for v1.3.0"

# Hotfix
git tag -a v1.2.1 -m "Hotfix v1.2.1"
```

- Tags anotados (`-a`) obligatorios en `main`.
- Push atómico: `git push origin v1.2.0` (dispara pipeline de release).

---

## Changelog

Generado automáticamente desde commits Conventional Commits con [`git-cliff`](https://github.com/orhun/git-cliff).

Ver [`CHANGELOG.md`](CHANGELOG.md) para el historial.

---

## Comunicación de Cambios

| Canal | Qué | Cuándo |
|-------|-----|--------|
| GitHub Releases | Notas + artifacts | En cada tag |
| `#buildy-releases` (Slack) | Anuncio +リンク | Inmediato post-release |
| `docs/RELEASE_NOTES_vX.Y.md` | Detalle migraciones | Para MINOR/MAJOR |
| Email stakeholders | Resumen ejecutivo | MAJOR only |

---

*Última actualización: 2026-12-06*