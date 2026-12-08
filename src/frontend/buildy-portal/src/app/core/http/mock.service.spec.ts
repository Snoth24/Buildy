import { firstValueFrom } from 'rxjs';
import { MockService } from './mock.service';
import { CANONICAL_SECTION_TYPES } from '../models';

describe('MockService', () => {
  let service: MockService;

  beforeEach(() => {
    service = new MockService();
  });

  it('provides at least 5 business templates using canonical SectionTypes', async () => {
    const res = await firstValueFrom(service.getTemplates());
    const data = res.body as { items: Array<{ id: string; pages: Array<{ sections: Array<{ type: string }> }> }> };
    expect(data.items.length).toBeGreaterThanOrEqual(5);

    const usedTypes = new Set(
      data.items.flatMap(t => t.pages.flatMap(p => p.sections.map(s => s.type)))
    );
    for (const type of usedTypes) {
      expect(CANONICAL_SECTION_TYPES).toContain(type);
    }
  });

  it('creates a website from template, publishes it, and captures a traceable lead', async () => {
    const created = await firstValueFrom(
      service.createWebsite({
        name: 'Veterinaria Norte',
        slug: 'vet-norte',
        templateId: 'tpl-vet'
      })
    );
    expect(created.status).toBe(201);
    const site = created.body!;
    expect(site.status).toBe('draft');
    expect(site.pages.length).toBeGreaterThan(0);

    const published = await firstValueFrom(service.publishWebsite(site.id));
    expect(published.body!.status).toBe('published');
    expect(published.body!.publishedUrl).toContain('vet-norte');

    const leadRes = await firstValueFrom(
      service.submitPublicLead({
        websiteId: site.id,
        source: 'form',
        data: { nombre: '<b>Pedro</b>', email: 'pedro@test.com' }
      })
    );
    expect(leadRes.status).toBe(201);
    expect(leadRes.body!.websiteId).toBe(site.id);
    expect(leadRes.body!.data['nombre']).toBe('Pedro');
  });

  it('generates an AI draft without saving until createFromAiProposal is approved', async () => {
    const before = await firstValueFrom(service.getWebsites());
    const initialCount = (before.body as { totalItems: number }).totalItems;

    const draftRes = await firstValueFrom(
      service.generateAiSiteDraft({
        businessDescription: 'Tengo una panadería artesanal en Lima',
        language: 'es',
        tone: 'cercano'
      })
    );
    const proposal = draftRes.body!;
    expect(proposal.pages.length).toBeGreaterThan(0);

    const afterDraft = await firstValueFrom(service.getWebsites());
    expect((afterDraft.body as { totalItems: number }).totalItems).toBe(initialCount);

    const approved = await firstValueFrom(
      service.createFromAiProposal({
        proposal,
        siteName: 'Panadería El Sol',
        slug: 'panaderia-el-sol'
      })
    );
    expect(approved.status).toBe(201);
    expect(approved.body!.status).toBe('draft');
  });

  it('reports AI usage with the backend contract and answers 429 when credits run out', async () => {
    const before = (await firstValueFrom(service.getAiUsage())).body!;
    expect(before).toEqual(expect.objectContaining({ current: expect.any(Number), maximum: expect.any(Number), resetsAt: expect.any(String) }));

    await firstValueFrom(service.generateAiSiteDraft({ businessDescription: 'Veterinaria de barrio en Lima', language: 'es' }));
    const after = (await firstValueFrom(service.getAiUsage())).body!;
    expect(after.current).toBe(before.current + 1);
    expect(after.remaining).toBe(before.remaining - 1);

    // Simulate an exhausted monthly quota instead of calling the (delayed) mock 80+ times.
    (service as unknown as { aiUsage: { remaining: number } }).aiUsage.remaining = 0;

    let status = 0;
    try {
      await firstValueFrom(service.generateAiSiteDraft({ businessDescription: 'Veterinaria de barrio en Lima' }));
    } catch (err: any) {
      status = err.status;
    }
    expect(status).toBe(429);
  });

  it('rejects custom domain connection when downgraded to Free plan', async () => {
    await firstValueFrom(service.changePlan({ planId: 'plan-free' }));

    let errorStatus = 0;
    try {
      await firstValueFrom(service.connectDomain('site-1', { customDomain: 'ejemplo.com' }));
    } catch (err: any) {
      errorStatus = err.status;
    }
    expect(errorStatus).toBe(403);
  });
});
