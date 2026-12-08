import {
  ApiPage,
  ApiPlan,
  ApiTemplate,
  ApiWebsite,
  mapDashboardStats,
  mapPage,
  mapPlan,
  mapSubscription,
  mapTemplate,
  mapWebsite,
  parseJson,
  toPaginated
} from './api-mappers';

const freePlan: ApiPlan = {
  id: 'a0b7b177-2df6-45f1-b752-7c42497e9f01',
  code: 'free',
  name: 'Free',
  monthlyPriceMinorUnits: 0,
  currency: 'PEN',
  limits: { Websites: 1, PagesPerWebsite: 5, StorageMb: 500, CustomDomains: 0, AiGenerationsPerMonth: 5, LeadsPerMonth: 100 }
};

const proPlan: ApiPlan = { ...freePlan, id: 'pro-id', code: 'pro', name: 'Pro', monthlyPriceMinorUnits: 4900 };

describe('api-mappers', () => {
  it('maps plans by code, with prices in currency units and named limits', () => {
    const plan = mapPlan(proPlan);

    expect(plan.id).toBe('pro');
    expect(plan.displayName).toBe('Pro');
    expect(plan.priceMonthly).toBe(49);
    expect(plan.isPopular).toBe(true);
    expect(plan.limits.websites).toBe(1);
    expect(plan.limits.storageMb).toBe(500);
    expect(plan.limits.aiCreditsPerMonth).toBe(5);
  });

  it('maps the subscription plan code to the portal plan id and normalizes the status', () => {
    const plans = [mapPlan(freePlan), mapPlan(proPlan)];
    const sub = mapSubscription(
      {
        id: '00000000-0000-0000-0000-000000000000',
        planCode: 'free',
        status: 'Active',
        currentPeriodStart: '2026-12-07T00:00:00Z',
        currentPeriodEnd: '2027-01-07T00:00:00Z',
        cancelAtPeriodEnd: false
      },
      plans
    );

    expect(sub.planId).toBe('free');
    expect(sub.plan.displayName).toBe('Free');
    expect(sub.status).toBe('active');
  });

  it('parses the JSON text columns of a template into pages, sections and tags', () => {
    const api: ApiTemplate = {
      id: 't1',
      name: 'veterinaria-moderna',
      displayName: 'Veterinaria Moderna',
      description: 'Para veterinarias',
      category: 'medical',
      tagsJson: '["mascotas","citas"]',
      previewImageUrl: '/p.png',
      thumbnailUrl: '/t.png',
      globalStylesJson: '{"primaryColor":"#059669"}',
      seoDefaultsJson: '{}',
      pagesJson: JSON.stringify([
        {
          title: 'Inicio',
          slug: '',
          isHome: true,
          sections: [{ type: 'hero', name: 'Portada', propsJson: '{"headline":"Hola"}', stylesJson: '{"padding":"4rem 2rem"}' }]
        },
        { title: 'Contacto', slug: 'contacto', sections: [] }
      ]),
      isSystem: true,
      version: '1.0.0'
    };

    const tpl = mapTemplate(api);

    expect(tpl.tags).toEqual(['mascotas', 'citas']);
    expect(tpl.category).toBe('medical');
    expect(tpl.pages).toHaveLength(2);
    expect(tpl.pages[0].isHome).toBe(true);
    expect(tpl.pages[1].isHome).toBe(false);
    expect(tpl.pages[0].sections[0].props).toEqual({ headline: 'Hola' });
    expect(tpl.pages[0].sections[0].styles).toEqual({ padding: '4rem 2rem' });
  });

  it('keeps unknown template categories inside the portal set and survives invalid JSON', () => {
    const tpl = mapTemplate({
      id: 't2', name: 'x', displayName: 'X', description: '', category: 'unknown', tagsJson: 'not json',
      previewImageUrl: '', thumbnailUrl: '', globalStylesJson: '', seoDefaultsJson: '', pagesJson: '{}',
      isSystem: false, version: '1'
    });

    expect(tpl.category).toBe('other');
    expect(tpl.tags).toEqual([]);
    expect(tpl.pages).toEqual([]);
  });

  it('maps websites and list items: lowercase status, *Utc dates, JSON settings and page count', () => {
    const api: ApiWebsite = {
      id: 'w1',
      tenantId: 'tn',
      name: 'Patitas',
      slug: 'patitas',
      description: null,
      templateId: null,
      status: 'published',
      publishedUrl: 'https://patitas.buildy.local',
      customDomain: null,
      customDomainStatus: 'None',
      sslStatus: 'None',
      seoJson: '{"defaultTitle":"Patitas"}',
      pagesCount: 3,
      createdAtUtc: '2026-12-07T00:00:00Z',
      updatedAtUtc: '2026-12-07T01:00:00Z',
      publishedAtUtc: '2026-12-07T02:00:00Z'
    };

    const site = mapWebsite(api);

    expect(site.status).toBe('published');
    expect(site.description).toBeUndefined();
    expect(site.seo.defaultTitle).toBe('Patitas');
    expect(site.settings.defaultLanguage).toBe('es');
    expect(site.pages).toEqual([]);
    expect(site.pagesCount).toBe(3);
    expect(site.createdAt).toBe('2026-12-07T00:00:00Z');
    expect(site.publishedAt).toBe('2026-12-07T02:00:00Z');
  });

  it('maps pages: nested SEO from flat fields and sections sorted by order', () => {
    const api: ApiPage = {
      id: 'p1',
      websiteId: 'w1',
      title: 'Inicio',
      slug: '',
      description: null,
      order: 0,
      isHome: true,
      isPublished: false,
      seoTitle: 'Inicio | Patitas',
      seoDescription: 'Veterinaria',
      seoKeywords: 'mascotas, vacunas ,',
      noIndex: false,
      createdAtUtc: 'c',
      updatedAtUtc: 'u',
      publishedAtUtc: null,
      ogImageUrl: null,
      sections: [
        { id: 's2', pageId: 'p1', type: 'footer', order: 1, name: null, props: {}, styles: {}, isVisible: true, createdAtUtc: 'c', updatedAtUtc: 'u' },
        { id: 's1', pageId: 'p1', type: 'hero', order: 0, name: 'Portada', props: { headline: 'Hola' }, styles: null, isVisible: true, createdAtUtc: 'c', updatedAtUtc: 'u' }
      ]
    };

    const page = mapPage(api);

    expect(page.seo.title).toBe('Inicio | Patitas');
    expect(page.seo.keywords).toEqual(['mascotas', 'vacunas']);
    expect(page.sections.map(s => s.id)).toEqual(['s1', 's2']);
    expect(page.sections[0].styles).toEqual({});
    expect(page.sections[0].components).toEqual([]);
  });

  it('builds the dashboard from Sites counters and the subscription limits', () => {
    const sub = mapSubscription(
      { id: 's', planCode: 'free', status: 'Active', currentPeriodStart: 'a', currentPeriodEnd: 'b', cancelAtPeriodEnd: false },
      [mapPlan(freePlan)]
    );

    const stats = mapDashboardStats(
      { totalWebsites: 1, publishedWebsites: 1, draftWebsites: 0, totalLeads: 4, totalMediaFiles: 2, totalMediaBytes: 52428800 },
      sub
    );

    expect(stats.websites.total).toBe(1);
    expect(stats.subscription.usage.websites.percentage).toBe(100);
    expect(stats.storage.usedMb).toBe(50);
    expect(stats.storage.limitMb).toBe(500);
    expect(stats.leads.total).toBe(4);
  });

  it('wraps plain arrays as a single page and parses JSON defensively', () => {
    expect(toPaginated([1, 2]).totalItems).toBe(2);
    expect(parseJson('{"a":1}', {})).toEqual({ a: 1 });
    expect(parseJson('[1]', {})).toEqual({});
    expect(parseJson(null, [])).toEqual([]);
  });
});
