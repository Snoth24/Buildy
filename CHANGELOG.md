# Changelog

Todos los cambios notables en este proyecto se documentan en este archivo.

El formato está basado en [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/),
y este proyecto se adhiere a [Semantic Versioning](https://semver.org/lang/es/).

---

## [Unreleased] - rama `dev`

### Added
- Documentación raíz completa (README, CONTRIBUTING, CODE_OF_CONDUCT, LICENSE, CHANGELOG, VERSIONING, SECURITY)
- MVP Scope documentado en `docs/mvp-scope.md`
- Local setup guide en `docs/guides/local-setup.md`

### Changed
- README.md reemplazado placeholder con documentación real del proyecto

### Fixed
- N/A

### Security
- N/A

---

## [0.1.0] - 2026-12-05 (Inicial)

### Added
- Estructura base del monorepo modular (.NET 10 + Angular 22)
- Módulos: Identity, Billing, Sites, AI, Analytics, Automation, Commerce, CRM, ERP
- Infraestructura: Terraform (ADR-0001), .NET Aspire para local dev
- Autenticación multi-tenant con roles Owner/Admin/Editor/Viewer
- Planes Free/Pro/Business + suscripciones
- Catálogo de plantillas + editor visual en Angular (PrimeNG)
- Publicación en subdominio `*.buildy.app`
- Captación de leads + WhatsApp
- SEO básico + gestión multimedia
- Laby AI: propuestas de estructura/contenido
- Observabilidad: health checks, OpenTelemetry, auditoría
- Tests: xUnit (backend), Vitest (frontend)

---

## Formato de Entradas

### Tipos de Cambios

- `Added` para nuevas funcionalidades
- `Changed` para cambios en funcionalidades existentes
- `Deprecated` para funcionalidades que serán removidas
- `Removed` para funcionalidades removidas
- `Fixed` para correcciones de bugs
- `Security` para vulnerabilidades corregidas

### Versionado

- **MAJOR**: Cambios incompatibles en API pública
- **MINOR**: Funcionalidad nueva compatible hacia atrás
- **PATCH**: Correcciones de bugs compatibles hacia atrás
- **Pre-release**: `-alpha`, `-beta`, `-rc.N` (ej. `v0.2.0-beta.1`)

### Generación Automática

Este CHANGELOG se genera automáticamente con [`git-cliff`](https://github.com/orhun/git-cliff) en el pipeline de release:

```bash
git-cliff --config .cliff.toml -o CHANGELOG.md
```

La configuración `.cliff.toml` está en la raíz del repo (por crear).