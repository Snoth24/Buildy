# Entorno local de Buildy

## Requisitos

- .NET 10 SDK.
- Docker Desktop iniciado con contenedores Linux.
- Node.js compatible con Angular 22 y npm 11.20.0 (`src/frontend/buildy-portal/package.json` declara esa versión de npm).
- Puertos locales disponibles: 1433 (SQL Server), 6379 (Redis), 8081 (Redis Commander) y 4200 (Angular). Aspire asigna los puertos de API y dashboard.

Verifica las herramientas desde PowerShell:

```powershell
dotnet --version
docker info
node --version
npm --version
```

`docker info` debe mostrar tanto la sección Client como Server sin errores.

## Preparar el frontend

Desde la raíz del repositorio instala las dependencias del portal:

```powershell
Push-Location src/frontend/buildy-portal
npm install --no-package-lock
Pop-Location
```

El proyecto todavía no contiene `package-lock.json`; por ello, la instalación no está bloqueada a versiones transitivas exactas. Se solicitó al Agente B agregar el lockfile para poder reemplazar este paso por `npm ci`.

En la verificación actual, `npm install --no-package-lock` falla porque el manifiesto solicita `primeng@^22.3.0`, versión que npm no encuentra. La instalación y el arranque del frontend quedan pendientes de que el Agente B alinee las versiones publicadas y genere el lockfile.

## Configurar el secreto local de SQL Server

AppHost usa .NET User Secrets para el parámetro requerido `Parameters:sql-password`. Define una contraseña local fuerte; el valor se guarda fuera del repositorio:

```powershell
dotnet user-secrets set "Parameters:sql-password" "<reemplazar-por-una-contraseña-local>" --project src/backend/AppHost/Buildy.AppHost.csproj
```

No escribas contraseñas ni cadenas de conexión en `appsettings*.json`. Aspire distribuye la conexión de SQL Server a la API mediante referencias de recursos. User Secrets se guarda en el perfil del usuario y no se debe copiar al repositorio.

## Configurar autenticación local

La API requiere un secreto JWT local de al menos 32 caracteres. Configúralo en
User Secrets antes de iniciar Aspire:

```powershell
$jwtKey = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
dotnet user-secrets set "Authentication:Jwt:SigningKey" $jwtKey --project src/backend/Api/Buildy.Api.csproj
```

La recuperación de contraseña envía un correo con un proveedor SMTP. Configura
sus credenciales por User Secrets y la URL de restablecimiento del frontend
siguiendo [auth-flow.md](api/auth-flow.md). No habilites SMTP con credenciales
de producción en el entorno local.

## Iniciar Buildy

Desde la raíz del repositorio:

```powershell
dotnet run --project src/backend/AppHost/Buildy.AppHost.csproj
```

AppHost inicia la API, el servidor Angular cuando sus dependencias npm están instaladas, SQL Server con el recurso de conexión `buildydb` (base local `Buildy_Development`), Redis y Azurite con el recurso de blobs `blobs`. SQL Server, Redis y Azurite requieren que Docker Desktop esté iniciado. Los datos de SQL Server y Redis se mantienen en volúmenes persistentes.

Antes de iniciar la API por primera vez, aplica las migraciones de Identity siguiendo [persistence.md](persistence.md); la API requiere la fila `RedisCacheEnabled` en `platform.FeatureFlags`. El flag se crea apagado y puede habilitar Redis posteriormente desde SQL Server.

Abre la URL del dashboard de Aspire que aparece en la consola. Comprueba que los recursos `api`, `frontend`, `sqlserver`, `redis` y `storage` estén iniciados. La API expone `/health` y `/alive` en Development; `/health` valida que la API responde y `/alive` su estado de vida. La API también publica OpenAPI en `/openapi/v1.json` durante Development. Usa los enlaces de endpoints del dashboard, ya que el puerto de API se asigna dinámicamente.

Detén el entorno con `Ctrl+C`. Las dependencias y volúmenes persistentes se conservan para el próximo inicio.

## Configuración por ambiente

- `src/backend/AppHost/appsettings.json` contiene valores comunes no sensibles.
- `src/backend/AppHost/appsettings.Development.json` define el nombre local de la base de datos y ajustes de logging.
- `src/backend/Api/appsettings.json` y `appsettings.Development.json` contienen únicamente configuración no sensible.
- Para secretos locales usa `dotnet user-secrets`; para otros ambientes, usa variables de entorno o el almacén de secretos del entorno de despliegue. No guardes secretos en el repositorio.

Los nombres de recursos y endpoints se configuran en `src/backend/AppHost/Program.cs`; las conexiones de base de datos, Redis y blobs llegan a la API mediante referencias de Aspire.
