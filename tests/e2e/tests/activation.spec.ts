import { expect, test, type Page, type Response } from '@playwright/test';

/**
 * Activation flow of docs/mvp-scope.md, through the portal and the real API:
 * registro → plan → plantilla → personalizar → publicar → URL pública, in under 300 seconds.
 *
 * Every run uses a new account and a new tenant (unique email and slug), so it needs no seed data
 * and can run any number of times against the same database.
 */

const MAX_SECONDS = 300;
const TEMPLATE = process.env.E2E_TEMPLATE ?? 'veterinaria-moderna';
const PASSWORD = 'Buildy!E2e-2026-pass';

function publicSiteUrl(slug: string): string {
  const pattern = process.env.E2E_PUBLIC_SITE_URL ?? 'https://{slug}.buildy.localhost:7050';
  return pattern.replace('{slug}', slug);
}

/** Runs the action and waits for the API call it triggers to succeed. */
async function expectApiCall(page: Page, method: string, path: RegExp, action: () => Promise<void>): Promise<Response> {
  const [response] = await Promise.all([
    page.waitForResponse(r => r.request().method() === method && path.test(new URL(r.url()).pathname)),
    action()
  ]);
  expect(response.status(), `${method} ${response.url()}`).toBeLessThan(300);
  return response;
}

test('crear y publicar un sitio en menos de 5 minutos', async ({ page, context }, testInfo) => {
  const run = `${Date.now().toString(36)}${Math.floor(Math.random() * 1296).toString(36)}`;
  const email = `e2e.${run}@example.com`;
  const slug = `e2e-${run}`;
  const headline = `Veterinaria Patitas ${run}`;
  const whatsapp = '51999888777';
  const started = Date.now();

  await test.step('1. Registro de un usuario nuevo', async () => {
    await page.goto('/auth/register');
    await page.locator('#displayName').fill('Ana E2E');
    await page.locator('#tenantName').fill(`Veterinaria ${run}`);
    await page.locator('#email').fill(email);
    await page.locator('input#password').fill(PASSWORD);
    await page.locator('input#confirmPassword').fill(PASSWORD);
    await page.locator('p-checkbox').click();
    await expectApiCall(page, 'POST', /\/api\/auth\/register$/, () =>
      page.locator('[data-testid="register-submit"] button').click()
    );
    await expect(page).toHaveURL(/\/sites\/create/);
  });

  await test.step('2. Elegir plan (Free)', async () => {
    // A new tenant starts on Free. The wizard preselects the current plan once the subscription
    // loads; continuing before that would treat Free as a plan change, so wait for it.
    const freeCard = page.locator('[data-testid="plan-card-free"]');
    await expect(freeCard).toHaveClass(/selected/);
    await freeCard.click();
    await page.locator('[data-testid="plans-continue"] button').click();
    await expect(page.locator('[data-testid="templates-continue"]')).toBeVisible();
  });

  await test.step(`3. Elegir plantilla (${TEMPLATE})`, async () => {
    await page.locator(`[data-testid="template-card-${TEMPLATE}"]`).click();
    await page.locator('[data-testid="templates-continue"] button').click();
    await page.locator('#name').fill(`Veterinaria ${run}`);
    await page.locator('#slug').fill(slug);
    await page.locator('#slug').blur();
    await expectApiCall(page, 'POST', /\/api\/sites\/websites$/, () =>
      page.locator('[data-testid="create-site-submit"] button').click()
    );
    await expect(page).toHaveURL(/\/builder\/[0-9a-f-]{36}/);
  });

  await test.step('4. Cambiar el título y el contacto', async () => {
    // The builder autosaves 1.5 s after the last change; wait for the save that carries both edits.
    // ("Guardar" would only force it sooner, and it turns disabled as soon as autosave runs.)
    const saved = page.waitForResponse(
      r => {
        const body = r.request().postData() ?? '';
        return r.request().method() === 'PUT' &&
          /\/api\/sites\/pages\/[0-9a-f-]+\/sections$/.test(new URL(r.url()).pathname) &&
          body.includes(headline) &&
          body.includes(whatsapp);
      },
      { timeout: 20_000 }
    );

    await page.locator('[data-testid="canvas-section-hero"]').first().click();
    await page.locator('[id$="-headline"]').fill(headline);
    await page.locator('[data-testid="canvas-section-whatsapp"]').first().click();
    await page.locator('[id$="-phoneNumber"]').fill(whatsapp);

    expect((await saved).status()).toBeLessThan(300);
    await expect(page.locator('[data-testid="builder-save"] button')).toBeDisabled();
  });

  await test.step('5. Publicar', async () => {
    const response = await expectApiCall(page, 'POST', /\/api\/sites\/websites\/[0-9a-f-]+\/publish$/, () =>
      page.locator('[data-testid="builder-publish"] button').click()
    );
    const site = (await response.json()) as { status: string; publishedUrl?: string };
    expect(site.status.toLowerCase()).toBe('published');
    expect(site.publishedUrl).toContain(slug);
  });

  await test.step('6. Abrir la URL pública y ver el título nuevo', async () => {
    const publicPage = await context.newPage();
    const response = await publicPage.goto(publicSiteUrl(slug));
    expect(response?.status()).toBe(200);
    await expect(publicPage.getByRole('heading', { level: 1 })).toContainText(headline);
    await expect(publicPage.locator(`a[href*="wa.me/${whatsapp}"]`).first()).toBeVisible();
  });

  const seconds = (Date.now() - started) / 1000;
  testInfo.annotations.push({ type: 'activation-seconds', description: seconds.toFixed(1) });
  console.log(`Tiempo de activación: ${seconds.toFixed(1)} s (objetivo ≤ ${MAX_SECONDS} s)`);
  expect(seconds, `activación en ${seconds.toFixed(1)} s`).toBeLessThanOrEqual(MAX_SECONDS);
});
