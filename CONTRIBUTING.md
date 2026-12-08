# Guía de Contribución

Gracias por tu interés en contribuir a **Buildy Platform**. Este documento describe el flujo de trabajo, convenciones y estándares para mantener la calidad y coherencia del proyecto.

---

## 📋 Flujo de Trabajo (GitHub Flow simplificado)

1. **Issues first**: Todo cambio nace de un issue (bug, feature, docs, chore, refactor).
2. **Rama desde `dev`**: `git checkout dev && git pull && git checkout -b <tipo>/<issue-id>-<slug>`
   - Tipos: `feat`, `fix`, `docs`, `chore`, `refactor`, `test`, `perf`, `security`
   - Ejemplo: `feat/142-add-site-preview`
3. **Commits atómicos + Conventional Commits** (ver abajo).
4. **PR a `dev`**: Título = commit principal; descripción = qué, por qué, cómo probar.
5. **Checks obligatorios**: Build, tests, lint, security scan deben pasar.
6. **Code Review**: Mínimo 1 aprobación; resolver todos los comentarios.
7. **Squash & merge** a `dev`; borrar rama remota.
8. **Release**: Tags desde `main` (protegida) vía pipeline.

---

## 📝 Convenciones de Commits (Conventional Commits 1.0.0)

```
<tipo>[ámbito opcional]: <descripción corta imperativa>

[cuerpo opcional: qué y por qué, no cómo]

[footer opcional: BREAKING CHANGE, closes #123]
```

| Tipo | Cuándo usarlo |
|------|---------------|
| `feat` | Nueva funcionalidad de usuario |
| `fix` | Corrección de bug |
| `docs` | Solo documentación |
| `chore` | Mantenimiento (deps, tooling, CI) |
| `refactor` | Reorganización sin cambio de comportamiento |
| `test` | Añadir/modificar tests |
| `perf` | Mejora de rendimiento |
| `security` | Parche de seguridad |
| `ci` | Cambios en pipelines |
| `build` | Sistema de build / dependencias |

**Ejemplos:**

```
feat(sites): add template gallery with infinite scroll

fix(billing): prevent duplicate subscription on webhook retry

docs(architecture): add C4 container diagram for Sites module

chore(deps): upgrade Angular to 22.3.2

refactor(identity): extract tenant resolution to middleware

test(sites): add integration tests for site publish flow
```

---

## 🎨 Code Style & Formatting

### Backend (.NET 10)

- **EditorConfig**: raíz del repo (`.editorconfig`) — aplica a todo el solution.
- **Formato**: `dotnet format --verify-no-changes` en CI.
- **Analyzers**: `Microsoft.NetCore.Analyzers`, `SonarAnalyzer.CSharp`, `StyleCop.Analyzers`.
- **Naming**: PascalCase (tipos, métodos públicos), camelCase (parámetros, locals), `_camelCase` (campos privados).
- **Nullability**: `nullable: enable` en todos los proyectos; `?` explícito.
- **Records** para DTOs / Value Objects; `required` init props.
- **Primary constructors** en C# 12+.
- **File-scoped namespaces**.

### Frontend (Angular 22 + TypeScript 6)

- **Prettier** (`.prettierrc`): single quotes, 100 cols, trailing comma ES5.
- **ESLint** (`eslint.config.js`): `angular-eslint`, `typescript-eslint`, `prettier`.
- **Standalone components** obligatorios; sin `NgModule` salvo `AppModule` legacy.
- **Signals** para estado local; `computed()` / `effect()` para derivados.
- **RxJS**: `takeUntilDestroyed()` para unsubscriptions; evitar `subscribe` manual.
- **Naming**: PascalCase (componentes, interfaces), camelCase (métodos, props), `kebab-case` (selectors, archivos).
- **Barrel exports** (`index.ts`) por feature.
- **OnPush** (o señales) — sin `Default` change detection.

### General

- **Line length**: 120 cols (backend), 100 cols (frontend).
- **UTF-8**, LF endings (`.gitattributes`).
- **No dead code** (unused imports, variables, métodos).

---

## ✅ Definition of Done (DoD)

Un PR se considera *done* cuando:

- [ ] Build pasa (`dotnet build --configuration Release` / `npm run build`)
- [ ] Tests pasan (`dotnet test` / `npm run test:ci`) — **cobertura ≥ 80% en código nuevo**
- [ ] Lint/format limpio (`dotnet format --verify-no-changes` / `npm run format --check`)
- [ ] Security scan limpio (`dotnet list package --vulnerable` / `npm audit`)
- [ ] Documentación actualizada (README, CHANGELOG, docs/ si aplica)
- [ ] Migration EF Core incluida si hay cambios de BD
- [ ] PR aprobado por al menos 1 reviewer del equipo propietario del módulo
- [ ] No `TODO`/`FIXME` sin issue vinculado
- [ ] Commits squasheados en merge; historia lineal limpia

---

## 🧪 Testing Expectations

| Capa | Framework | Qué testear |
|------|-----------|-------------|
| **Unit** | xUnit / Vitest | Domain logic, value objects, services puros, pipes, utils |
| **Integration** | xUnit + Testcontainers | EF Core repos, MediatR handlers, API endpoints, DB migrations |
| **Contract** | Pact / Refit | API consumers vs providers (módulos públicos) |
| **E2E** | Playwright (futuro) | Flujos críticos: registro → publicación sitio |

- **Naming**: `MethodName_Scenario_ExpectedResult` (xUnit), `describe('feature', () => { it('should...', () => {}) })` (Vitest)
- **Test data**: Builders / Object Mother pattern; fixtures compartidas en `Testing/Common`.
- **Determinismo**: Sin `DateTime.Now`, `Guid.NewGuid()`, random en tests — usar `TimeProvider`, `IGuidGenerator` inyectados.

---

## 🏷️ Versionado & Releases

Ver [`VERSIONING.md`](VERSIONING.md) y [`CHANGELOG.md`](CHANGELOG.md).

- `dev` = próxima versión *pre-release* (nightly).
- `main` = versiones estables (tags `vX.Y.Z`).
- Hotfixes: rama `hotfix/vX.Y.Z` desde tag → PR a `main` + backport a `dev`.

---

## 🔒 Seguridad

- **Nunca** commitear secretos (connection strings, keys, tokens). Usar Azure Key Vault / GitHub Secrets / `.env.local` (gitignored).
- `dotnet user-secrets` para desarrollo local.
- Dependabot + `dotnet list package --vulnerable` + `npm audit` en CI.
- Reportar vulnerabilidades: `security@itlab.pe` (ver [`SECURITY.md`](SECURITY.md)).

---

## 🏗️ Arquitectura: Reglas de Módulos

- **Límites estrictos**: Un módulo no referencia internals de otro — solo contratos públicos (NuGet, MediatR requests, Integration Events).
- **Shared Kernel**: `BuildingBlocks` — solo abstracciones (interfaces, base classes, result types). Sin lógica de negocio.
- **Comunicación**:
  - Sync: MediatR (`IRequest`, `IRequestHandler`) dentro del proceso.
  - Async: Domain Events → Outbox → Integration Events (futuro: message broker).
- **BD por módulo**: Esquema propio (`sites`, `billing`, `identity`); sin FK cross-schema.

---

## 📂 Estructura de Ramas Protegidas

| Rama | Protección | Merge |
|------|------------|-------|
| `main` | Required reviews (1), status checks, linear history, no force push | Solo tags de release / hotfixes |
| `dev` | Required reviews (1), status checks | Squash merge desde feature branches |
| `release/*` | Solo para estabilización pre-release | Merge a `main` + tag |

---

## 🙋‍♀️ ¿Preguntas?

- Abre un issue tipo `question` o pregunta en `#buildy-dev` (Slack/Teams interno).
- Owner por módulo: ver `docs/modules/<module>/README.md` → `Owner team`.

---

*Última actualización: 2026-12-06*