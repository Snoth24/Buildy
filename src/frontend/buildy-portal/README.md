# BuildyPortal

This project was generated using [Angular CLI](https://github.com/angular/angular-cli) version 22.3.0.

## Development server

To start a local development server, run:

```bash
ng serve
```

Once the server is running, open your browser and navigate to `http://localhost:4200/`. The application will automatically reload whenever you modify any of the source files.

### Modos de ejecución

| Comando | Entorno | API |
|---|---|---|
| `npm start` (`ng serve`) | `environment.ts` | Simulada: el `mockInterceptor` responde todo, sin backend. |
| `npm run start:local` (`ng serve --configuration local`) | `environment.local.ts` | Real: el servidor de desarrollo reenvía `/api` a `BUILDY_API_URL` (por defecto `https://localhost:7050`) con `proxy.conf.mjs`. Es el modo que usa el AppHost. |
| `ng build` (producción) | `environment.prod.ts` | Real, en el mismo origen (`/api`). |

Con la API real, `core/http/api-mappers.ts` adapta los contratos del backend a los modelos del portal: códigos de plan, JSON guardado como texto, fechas `*Utc` y SEO de página plano. Lo aplica `BuildyApiService` solo cuando `useMocks` es `false`.

Para usar el modo `local` sin el AppHost, arranca el API y después:

```bash
BUILDY_API_URL=http://localhost:5080 npm run start:local
```

## Code scaffolding

Angular CLI includes powerful code scaffolding tools. To generate a new component, run:

```bash
ng generate component component-name
```

For a complete list of available schematics (such as `components`, `directives`, or `pipes`), run:

```bash
ng generate --help
```

## Building

To build the project run:

```bash
ng build
```

This will compile your project and store the build artifacts in the `dist/` directory. By default, the production build optimizes your application for performance and speed.

## Running unit tests

To execute unit tests with the [Vitest](https://vitest.dev/) test runner, use the following command:

```bash
ng test
```

## Running end-to-end tests

For end-to-end (e2e) testing, run:

```bash
ng e2e
```

Angular CLI does not come with an end-to-end testing framework by default. You can choose one that suits your needs.

## Additional Resources

For more information on using the Angular CLI, including detailed command references, visit the [Angular CLI Overview and Command Reference](https://angular.dev/tools/cli) page.
