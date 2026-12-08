import { TestBed } from '@angular/core/testing';
import { CANONICAL_SECTION_TYPES } from '../../../core/models';
import { BuilderDataSource } from '../data/builder-data-source';
import { FakeBuilderDataSource } from '../testing/fake-builder-data-source';
import { BuilderDraftStorage } from './builder-draft-storage';
import { BuilderStore } from './builder.store';

describe('BuilderStore (Tarea 9)', () => {
  let data: FakeBuilderDataSource;
  let store: BuilderStore;
  let drafts: BuilderDraftStorage;

  function setup(fake = new FakeBuilderDataSource()): void {
    data = fake;
    TestBed.configureTestingModule({
      providers: [BuilderStore, { provide: BuilderDataSource, useValue: data }]
    });
    store = TestBed.inject(BuilderStore);
    drafts = TestBed.inject(BuilderDraftStorage);
    store.autosaveDelayMs = 50;
  }

  beforeEach(() => {
    localStorage.clear();
    TestBed.resetTestingModule();
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('loads the site, selects the home page and its first section', () => {
    setup();
    store.load('site-1');

    expect(store.loading()).toBe(false);
    expect(store.website()?.name).toBe('Mi Veterinaria');
    expect(store.activePage()?.id).toBe('page-home');
    expect(store.selectedSectionId()).toBe('s-hero');
    expect(store.saveState()).toBe('saved');
  });

  it('adds every canonical SectionType with default content', () => {
    setup();
    store.load('site-1');

    for (const type of CANONICAL_SECTION_TYPES) {
      const id = store.addSection(type);
      const section = store.sections().find(s => s.id === id);
      expect(section?.type).toBe(type);
      expect(Object.keys(section!.props).length).toBeGreaterThan(0);
    }
    expect(store.sections().length).toBe(3 + CANONICAL_SECTION_TYPES.length);
    expect(store.dirtyPageIds().has('page-home')).toBe(true);
  });

  it('inserts a dropped palette item at the drop position and keeps order normalized', () => {
    setup();
    store.load('site-1');

    const id = store.addSection('cta', 1);

    expect(store.sections().map(s => s.id)).toEqual(['s-hero', id, 's-services', 's-footer']);
    expect(store.sections().map(s => s.order)).toEqual([0, 1, 2, 3]);
    expect(store.selectedSectionId()).toBe(id);
  });

  it('reorders, duplicates and removes sections with undo/redo', () => {
    setup();
    store.load('site-1');

    store.moveSection(0, 2);
    expect(store.sections().map(s => s.id)).toEqual(['s-services', 's-footer', 's-hero']);

    store.duplicateSection('s-footer');
    expect(store.sections().length).toBe(4);
    expect(store.sections()[2].type).toBe('footer');
    expect(store.sections()[2].id).not.toBe('s-footer');

    store.removeSection('s-hero');
    expect(store.sections().some(s => s.id === 's-hero')).toBe(false);

    store.undo();
    store.undo();
    store.undo();
    expect(store.sections().map(s => s.id)).toEqual(['s-hero', 's-services', 's-footer']);
    expect(store.canUndo()).toBe(false);

    store.redo();
    expect(store.sections().map(s => s.id)).toEqual(['s-services', 's-footer', 's-hero']);
  });

  it('coalesces fast typing in the same field into one undo step', () => {
    setup();
    store.load('site-1');

    store.updateProp('s-hero', 'headline', 'H');
    store.updateProp('s-hero', 'headline', 'Ho');
    store.updateProp('s-hero', 'headline', 'Hola mundo');
    expect(store.sections()[0].props['headline']).toBe('Hola mundo');

    store.undo();
    expect(store.sections()[0].props['headline']).toBe('Hola');
  });

  it('edits list items, normalizing legacy string items', () => {
    setup();
    store.load('site-1');

    store.updateListItem('s-services', 'items', 0, 'description', 'Chequeo general');
    store.addListItem('s-services', 'items');
    store.moveListItem('s-services', 'items', 2, 0);
    store.removeListItem('s-services', 'items', 1);

    const items = store.sections()[1].props['items'] as Record<string, string>[];
    expect(items).toEqual([
      { title: 'Nuevo servicio', description: 'Descripción breve' },
      { title: 'Vacunas' }
    ]);
  });

  it('autosaves after the debounce with sanitized content and clears the local draft', async () => {
    vi.useFakeTimers();
    setup();
    store.load('site-1');

    store.updateProp('s-hero', 'headline', '<img src=x onerror=alert(1)>Bienvenidos');
    store.updateProp('s-hero', 'ctaHref', 'javascript:alert(1)');
    store.updateStyle('s-hero', 'backgroundColor', 'red;background:url(x)');
    expect(drafts.read('site-1', 'page-home')).not.toBeNull();
    expect(store.saveState()).toBe('dirty');

    await vi.advanceTimersByTimeAsync(60);

    expect(data.saveCalls.length).toBe(1);
    const hero = data.saveCalls[0].sections[0];
    expect(hero.props['headline']).toBe('Bienvenidos');
    expect(hero.props['ctaHref']).toBe('');
    expect(hero.styles.backgroundColor).toBeUndefined();
    expect(store.saveState()).toBe('saved');
    expect(drafts.read('site-1', 'page-home')).toBeNull();
    // The preview now shows exactly what the server stored.
    expect(store.sections()[0].props['headline']).toBe('Bienvenidos');
  });

  it('detects a conflict when the server version changed and lets the user keep local changes', async () => {
    setup();
    store.load('site-1');
    store.updateProp('s-hero', 'headline', 'Mi versión');
    data.touchOnServer('page-home');

    expect(await store.flush()).toBe(false);
    expect(store.saveState()).toBe('conflict');
    expect(store.conflict()?.pageId).toBe('page-home');
    expect(data.saveCalls.length).toBe(0);

    expect(await store.keepLocalVersion()).toBe(true);
    expect(data.saveCalls.length).toBe(1);
    expect(data.saveCalls[0].sections[0].props['headline']).toBe('Mi versión');
    expect(store.saveState()).toBe('saved');
  });

  it('resolves a conflict with the server version, discarding local edits of that page', async () => {
    setup();
    store.load('site-1');
    store.updateProp('s-hero', 'headline', 'Mi versión');
    data.touchOnServer('page-home');
    await store.flush();

    store.useServerVersion();

    expect(store.conflict()).toBeNull();
    expect(store.sections()[0].props['headline']).toBe('Hola');
    expect(store.saveState()).toBe('saved');
    expect(drafts.read('site-1', 'page-home')).toBeNull();
  });

  it('treats a 409 answer from the API as a conflict', async () => {
    setup();
    store.load('site-1');
    store.updateProp('s-hero', 'headline', 'X');
    data.respondConflict = true;

    expect(await store.flush()).toBe(false);
    expect(store.conflict()?.pageId).toBe('page-home');
  });

  it('keeps changes dirty and reports an error when saving fails', async () => {
    setup();
    store.load('site-1');
    store.updateProp('s-hero', 'headline', 'X');
    data.failSaves = true;

    expect(await store.flush()).toBe(false);
    expect(store.saveState()).toBe('error');
    expect(store.lastError()).toBe('Fallo simulado.');
    expect(store.hasUnsavedChanges()).toBe(true);

    data.failSaves = false;
    expect(await store.flush()).toBe(true);
    expect(store.saveState()).toBe('saved');
  });

  it('offers a local draft newer than the server on load and restores it', async () => {
    const fake = new FakeBuilderDataSource();
    const home = fake.pages[0];
    localStorage.setItem(
      `buildy.builder.draft.v1.site-1.page-home`,
      JSON.stringify({
        siteId: 'site-1',
        pageId: 'page-home',
        savedAt: '2026-02-01T00:00:00.000Z',
        baseUpdatedAt: home.updatedAt,
        sections: [{ ...home.sections[0], props: { headline: 'Borrador <b>local</b>' } }]
      })
    );
    setup(fake);
    store.load('site-1');

    const drafts = store.recoverableDrafts();
    expect(drafts.length).toBe(1);
    expect(drafts[0].serverChanged).toBe(false);
    // Drafts come from untrusted storage: they are sanitized before use.
    expect(drafts[0].sections[0].props['headline']).toBe('Borrador local');

    store.restoreDraft('page-home');
    expect(store.sections().length).toBe(1);
    expect(store.sections()[0].props['headline']).toBe('Borrador local');
    expect(store.hasUnsavedChanges()).toBe(true);
    expect(store.recoverableDrafts().length).toBe(0);

    await store.flush();
    expect(data.saveCalls[0].sections.length).toBe(1);
  });

  it('flags drafts whose server version changed and allows discarding them', () => {
    const fake = new FakeBuilderDataSource();
    localStorage.setItem(
      `buildy.builder.draft.v1.site-1.page-home`,
      JSON.stringify({
        siteId: 'site-1',
        pageId: 'page-home',
        savedAt: '2026-02-01T00:00:00.000Z',
        baseUpdatedAt: '2025-01-01T00:00:00.000Z',
        sections: []
      })
    );
    setup(fake);
    store.load('site-1');

    expect(store.recoverableDrafts()[0].serverChanged).toBe(true);
    store.discardDraft('page-home');
    expect(store.recoverableDrafts().length).toBe(0);
    expect(localStorage.getItem('buildy.builder.draft.v1.site-1.page-home')).toBeNull();
  });

  it('ignores drafts identical to the server version', () => {
    const fake = new FakeBuilderDataSource();
    const home = fake.pages[0];
    localStorage.setItem(
      `buildy.builder.draft.v1.site-1.page-home`,
      JSON.stringify({ siteId: 'site-1', pageId: 'page-home', savedAt: 'x', baseUpdatedAt: home.updatedAt, sections: home.sections })
    );
    setup(fake);
    store.load('site-1');

    expect(store.recoverableDrafts().length).toBe(0);
  });

  it('saves pending changes before publishing', async () => {
    setup();
    store.load('site-1');
    store.updateProp('s-hero', 'headline', 'Listo');

    const site = await store.publish();

    expect(data.saveCalls.length).toBe(1);
    expect(data.published).toBe(1);
    expect(site).not.toBeNull();
  });

  it('does not publish while a conflict is unresolved', async () => {
    setup();
    store.load('site-1');
    store.updateProp('s-hero', 'headline', 'X');
    data.touchOnServer('page-home');

    expect(await store.publish()).toBeNull();
    expect(data.published).toBe(0);
  });

  it('creates pages with a unique slug and selects them', () => {
    setup();
    store.load('site-1');

    store.addPage('Página de Servicios').subscribe();

    expect(store.activePage()?.title).toBe('Página de Servicios');
    expect(store.activePage()?.slug).toBe('pagina-de-servicios');
    expect(store.sections().length).toBe(0);
  });
});
