# Buildy — pruebas end-to-end

Proyecto Playwright independiente (no forma parte del pipeline). Recorre el flujo de activación del
MVP contra el portal y el API reales:

registro de un usuario nuevo → plan Free → plantilla → cambiar título y WhatsApp → publicar →
abrir la URL pública y comprobar el título nuevo.

La prueba falla si el recorrido completo supera **300 s**. El tiempo medido se imprime
(`Tiempo de activación: …`) y queda como anotación `activation-seconds` en el reporte.

## Requisitos

- El sistema levantado con el AppHost (`dotnet run --project src/backend/AppHost --launch-profile https`):
  API en `https://localhost:7050`, portal en modo `local` (API real, sin mocks) y
  `Sites:BaseDomain = buildy.localhost`, para que los sitios publicados se sirvan en
  `https://{slug}.buildy.localhost:7050`.
- Base de datos con las migraciones aplicadas. No hace falta seed: cada corrida crea su propio
  usuario, tenant y slug, así que puede repetirse sobre la misma base.
- Node 20 o superior.

## Ejecutar en local

```bash
cd tests/e2e
npm install
npx playwright install chromium   # una sola vez
E2E_BASE_URL=http://localhost:4200 npm test
```

En PowerShell: `$env:E2E_BASE_URL='http://localhost:4200'; npm test`.

`npm run test:headed` abre el navegador y `npm run report` muestra el último reporte HTML.
Cada corrida guarda traza y video en `test-results/` (`npx playwright show-trace test-results/**/trace.zip`).

## Variables de entorno

| Variable | Por defecto | Uso |
|---|---|---|
| `E2E_BASE_URL` | `http://localhost:4200` | URL del portal |
| `E2E_PUBLIC_SITE_URL` | `https://{slug}.buildy.localhost:7050` | Patrón de la URL pública; `{slug}` se reemplaza |
| `E2E_TEMPLATE` | `veterinaria-moderna` | Nombre de la plantilla a elegir |

## Selectores

La prueba usa atributos `data-testid` del portal (`register-submit`, `plan-card-{codigo}`,
`plans-continue`, `template-card-{nombre}`, `templates-continue`, `create-site-submit`,
`canvas-section-{tipo}`, `builder-save`, `builder-publish`) y los `id` de los campos de formulario.
Si se cambia alguno de esos elementos, mantén el atributo.
