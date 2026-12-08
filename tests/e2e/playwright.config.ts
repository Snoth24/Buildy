import { defineConfig, devices } from '@playwright/test';

/**
 * End-to-end tests of the Buildy activation flow (docs/mvp-scope.md).
 *
 * Environment:
 * - E2E_BASE_URL: the portal (default http://localhost:4200, the AppHost "frontend").
 * - E2E_PUBLIC_SITE_URL: published site URL with a {slug} placeholder
 *   (default https://{slug}.buildy.localhost:7050, the AppHost API with Sites:BaseDomain buildy.localhost).
 */
export default defineConfig({
  testDir: './tests',
  // The scenario itself must finish in 300 s (checked in the test); this is the hard stop.
  timeout: 360_000,
  expect: { timeout: 15_000 },
  fullyParallel: false,
  workers: 1,
  retries: 0,
  reporter: [['list'], ['html', { open: 'never' }]],
  use: {
    baseURL: process.env.E2E_BASE_URL ?? 'http://localhost:4200',
    // The local API uses the ASP.NET development certificate (or mkcert): accept it.
    ignoreHTTPSErrors: true,
    actionTimeout: 30_000,
    navigationTimeout: 30_000,
    trace: 'on',
    video: 'on',
    screenshot: 'only-on-failure',
    locale: 'es-PE',
    viewport: { width: 1366, height: 900 }
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'], viewport: { width: 1366, height: 900 } } }]
});
