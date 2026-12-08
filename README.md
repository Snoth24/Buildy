# Buildy Platform

[![Build Status](https://dev.azure.com/ITLab-PE/ContentMS/_apis/build/status/itlab-buildy-platform?branchName=dev)](https://dev.azure.com/ITLab-PE/ContentMS/_build/latest?definitionId=1&branchName=dev)
[![.NET](https://img.shields.io/badge/.NET-10-blueviolet)](https://dotnet.microsoft.com/)
[![Angular](https://img.shields.io/badge/Angular-22.3.2-red)](https://angular.io/)
[![Terraform](https://img.shields.io/badge/Terraform-1.9+-purple)](https://terraform.io/)
[![License](https://img.shields.io/badge/License-MIT-green)](LICENSE)

> **SaaS multi-tenant para construcción y publicación de sitios web en < 5 minutos.**

---

## 🎯 Visión General

**Buildy** es una plataforma modular que permite a emprendedores registrar una cuenta, elegir un plan y una plantilla profesional, personalizar el contenido esencial y publicar su sitio en un subdominio gratuito — todo en menos de 300 segundos (5 minutos).

La arquitectura está diseñada como **Modular Monolith** sobre .NET 10 / ASP.NET Core, con Angular 22 en el frontend y Terraform para infraestructura en Azure. Los 9 módulos de dominio (Identity, Billing, Sites, AI, Analytics, Automation, Commerce, CRM, ERP) evolucionarán independientemente sin reescribir límites de dominio.

### MVP Actual: **Buildy Sites (Fase 1)**

| Capacidad | Estado |
|-----------|--------|
| Registro multi-tenant + roles (Owner, Admin, Editor, Viewer) | ✅ |
| Planes Free / Pro / Business + suscripciones | ✅ |
| Catálogo de plantillas, páginas y secciones editables | ✅ |
| Portal Angular: selección guiada + edición visual | ✅ |
| Publicación en subdominio `*.buildy.app` | ✅ |
| Captación de leads (formularios + WhatsApp) | ✅ |
| SEO básico + gestión de archivos multimedia | ✅ |
| Laby AI: propuestas de estructura/contenido | ✅ |
| Observabilidad: health checks, OpenTelemetry, auditoría | ✅ |
| Infraestructura: Aspire local + Terraform Azure | ✅ |

**Fuera de alcance Fase 1:** Commerce, CRM, Automation, ERP activos; integraciones de pago específicas; microservicios/mensajería; IA autónoma.
---

## 🏗️ Arquitectura

```
┌─────────────────────────────────────────────────────────────────┐
│                        BUILDY PLATFORM                          │
├─────────────────────────────────────────────────────────────────┤
│  ┌─────────────┐  ┌─────────────┐  ┌─────────────┐             │
│  │   Angular   │  │  ASP.NET    │  │  Terraform  │             │
│  │  (Portal)   │◄─│  Core API   │  │  (Azure)    │             │
│  └─────────────┘  └──────┬──────┘  └─────────────┘             │
│         │                │                                      │
│         ▼                ▼                                      │
│  ┌─────────────────────────────────────────────┐               │
│  │           MODULAR MONOLITH (.NET 10)        │               │
│  │  ┌──────┐ ┌──────┐ ┌──────┐ ┌──────┐       │               │
│  │  │Identity│ │Billing│ │ Sites │ │  AI   │ ... │               │
│  │  └──────┘ └──────┘ └──────┘ └──────┘       │               │
│  └─────────────────────────────────────────────┘               │
│         │                │                │                    │
│         ▼                ▼                ▼                    │
│  ┌─────────────┐  ┌─────────────┐  ┌─────────────┐             │
│  │  SQL Server │  │    Redis    │  │  Blob       │             │
│  │  (EF Core + │  │ (HybridCache)│  │  Storage    │             │
│  │   Dapper)   │  │             │  │             │             │
│  └─────────────┘  └─────────────┘  └─────────────┘             │
└─────────────────────────────────────────────────────────────────┘
```

- **Backend**: .NET 10, ASP.NET Core, Minimal APIs, MediatR, EF Core + Dapper
- **Frontend**: Angular 22 (standalone components, signals), PrimeNG, RxJS, Vitest
- **Infra**: Terraform (ADR-0001), Azure (App Service, SQL, Redis, Key Vault, Front Door)
- **Local Dev**: .NET Aspire + Docker Compose
- **Testing**: xUnit (backend), Vitest (frontend), Testcontainers

---

## 🚀 Quickstart

### Prerrequisitos

| Herramienta | Versión | Notas |
|-------------|---------|-------|
| .NET SDK | 10.0.x | `dotnet --version` |
| Node.js | 22.x LTS | `node --version` |
| npm | 11.x | `npm --version` |
| Docker Desktop | Latest | Para Aspire / SQL / Redis |
| Azure CLI | 2.60+ | `az --version` |
| Terraform | 1.9+ | `terraform version` |

### Desarrollo Local (5 min)

```bash
# 1. Clonar y entrar
git clone https://dev.azure.com/ITLab-PE/ContentMS/_git/itlab-buildy-platform
cd itlab-buildy-platform

# 2. Restaurar herramientas .NET
dotnet tool restore

# 3. Levantar infraestructura local (Aspire)
cd src/backend
dotnet run --project AppHost/AppHost.csproj

# 4. En otra terminal: Frontend
cd src/frontend/buildy-portal
npm ci
npm start          # http://localhost:4200

# 5. Backend API (Swagger)
# https://localhost:7000/swagger  (puerto real en launchSettings.json)
```

> **Ver guía completa**: [`docs/guides/local-setup.md`](docs/guides/local-setup.md) 
---

## 📚 Documentación Clave

| Área | Documento |
|------|-----------|
| **Arquitectura general** | [`docs/architecture/overview.md`](docs/architecture/overview.md) |
| **Estructura de módulos** | [`docs/architecture/module-structure.md`](docs/architecture/module-structure.md) |
| **ADRs (decisiones)** | [`docs/adr/`](docs/adr/) |
| **APIs y contratos** | [`docs/api/overview.md`](docs/api/overview.md) |
| **Guías de desarrollo** | [`docs/guides/`](docs/guides/) |
| **Operaciones / Despliegue** | [`docs/operations/deployment-guide.md`](docs/operations/deployment-guide.md) |
| **Seguridad** | [`docs/security/threat-model.md`](docs/security/threat-model.md) |
| **Frontend (Angular)** | [`docs/frontend/component-library.md`](docs/frontend/component-library.md) |
| **Onboarding** | [`docs/onboarding/new-developer.md`](docs/onboarding/new-developer.md) |

---

## 🧪 Testing

```bash
# Backend
cd src/backend
dotnet test --configuration Release

# Frontend
cd src/frontend/buildy-portal
npm run test:ci
```

---

## 🤝 Contribuir

1. Lee [`CONTRIBUTING.md`](CONTRIBUTING.md) — workflow de PRs, convenciones de commits, code style.
2. Firma el [`CODE_OF_CONDUCT.md`](CODE_OF_CONDUCT.md).
3. Abre un issue o PR desde una rama `feat/`, `fix/`, `docs/`, `chore/`.

---

## 🔒 Seguridad

Reporta vulnerabilidades a **security@itlab.pe** — ver [`SECURITY.md`](SECURITY.md) para detalles y versiones soportadas.

---

## 📄 Licencia

MIT — ver [`LICENSE`](LICENSE).

---

## 📦 Release & Versionado

- **SemVer** estricto: `MAJOR.MINOR.PATCH`
- Changelog automático: [`CHANGELOG.md`](CHANGELOG.md)
- Políticas: [`VERSIONING.md`](VERSIONING.md)

---

## 🔗 Enlaces Útiles

- **Azure DevOps**: <https://dev.azure.com/ITLab-PE/ContentMS/_git/itlab-buildy-platform>
- **Pipeline CI/CD**: <https://dev.azure.com/ITLab-PE/ContentMS/_build>
- **Grafana (observabilidad)**: <https://grafana.itlab.pe> (interno)
- **Key Vault**: <https://buildy-kv.vault.azure.net/> (interno)  









 


 

