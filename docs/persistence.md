# Persistencia por módulo

SQL Server es la base relacional compartida; cada módulo conserva sus tablas y su historial de EF Core en un esquema propio (`identity` o `billing`). Las migraciones iniciales crean esos esquemas; Identity y Billing añadirán sus tablas cuando se implementen sus entidades. Los contextos de Identity y Billing heredan de `ModuleDbContext`; las entidades que implementen `ITenantOwned` reciben un filtro global por el tenant del request y el contexto asigna el tenant al insertar. `ITenantEntity` permanece como alias compatible.

Las lecturas Dapper deben incluir explícitamente `TenantId` en la consulta y enlazarlo como parámetro desde `ICurrentTenant`; Dapper no aplica filtros globales de EF Core. Los índices únicos de entidades tenant-scoped deben incluir `TenantId` para que la unicidad sea por tenant. No se añaden stored procedures sin una necesidad medida.

## Migraciones

La herramienta `dotnet-ef` está fijada en `.config/dotnet-tools.json`. Restaura la herramienta una vez con `dotnet tool restore`. Cada contexto tiene una fábrica de diseño que permite generar migraciones sin credenciales ni conexión a un servidor:

```powershell
dotnet ef migrations add AddIdentityEntities --project src\backend\Modules\Identity\Infrastructure\Buildy.Modules.Identity.Infrastructure.csproj --startup-project src\backend\Modules\Identity\Infrastructure\Buildy.Modules.Identity.Infrastructure.csproj --context IdentityDbContext --output-dir Persistence\Migrations
dotnet ef migrations add AddBillingEntities --project src\backend\Modules\Billing\Infrastructure\Buildy.Modules.Billing.Infrastructure.csproj --startup-project src\backend\Modules\Billing\Infrastructure\Buildy.Modules.Billing.Infrastructure.csproj --context BillingDbContext --output-dir Persistence\Migrations
```

Configura `BUILDY_SQL_CONNECTION_STRING` en el entorno local antes de ejecutar `dotnet ef database update`; no guardes la cadena en el repositorio. La tabla de historial de cada contexto se guarda en el esquema de su módulo.

Para aplicar la migración Identity que crea `platform.FeatureFlags` y siembra `RedisCacheEnabled` desactivado:

```powershell
dotnet ef database update --project src\backend\Modules\Identity\Infrastructure\Buildy.Modules.Identity.Infrastructure.csproj --startup-project src\backend\Modules\Identity\Infrastructure\Buildy.Modules.Identity.Infrastructure.csproj --context IdentityDbContext
```

La API requiere esa migración antes de iniciar. El estado de `RedisCacheEnabled` se puede cambiar en SQL Server y se vuelve a leer cada 30 segundos:

```sql
UPDATE [platform].[FeatureFlags]
SET [IsEnabled] = 1
WHERE [Name] = N'RedisCacheEnabled';
```

Usa `0` para desactivarlo. Verifica el resultado con `SELECT [Name], [IsEnabled] FROM [platform].[FeatureFlags] WHERE [Name] = N'RedisCacheEnabled';`. No elimines la fila: la API falla explícitamente si falta.

## Pruebas de aislamiento

`tests\Buildy.TestingSupport\MultiTenancy\TenantIsolationTestBase.cs` ofrece el contexto de tenant de prueba, un registro tenant-scoped y utilidades para sembrar y leer datos desde contextos aislados. Los proyectos `tests\Modules\Identity.Persistence.Tests` y `tests\Modules\Billing.Persistence.Tests` ejercitan la base; Sites puede reutilizarla sin depender de Identity o Billing.
