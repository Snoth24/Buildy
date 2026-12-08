import { TestBed } from '@angular/core/testing';
import { CanvasObjectDto } from '../../../core/models';
import { createCanvasObject, emptyCanvas } from '../canvas-editor/canvas-model';
import { BuilderDataSource } from '../data/builder-data-source';
import { FakeBuilderDataSource, makePage, makeSection } from '../testing/fake-builder-data-source';
import { BuilderStore } from './builder.store';

function objects(n: number): CanvasObjectDto[] {
  const c = emptyCanvas();
  return Array.from({ length: n }, () => createCanvasObject('rectangle', c));
}

/** Site with a canvas on the home page (n objects) and another canvas page (m objects). */
function siteWith(n: number, m = 0): FakeBuilderDataSource {
  return new FakeBuilderDataSource([
    makePage('page-home', [makeSection('s-hero', 'hero', { headline: 'Hola' }), makeSection('s-canvas', 'canvas', { ...emptyCanvas(), objects: objects(n) })], true),
    makePage('page-two', [makeSection('s-canvas-2', 'canvas', { ...emptyCanvas(), objects: objects(m) })])
  ]);
}

describe('BuilderStore — canvas (Stencils)', () => {
  let data: FakeBuilderDataSource;
  let store: BuilderStore;

  function setup(fake: FakeBuilderDataSource): void {
    data = fake;
    TestBed.configureTestingModule({ providers: [BuilderStore, { provide: BuilderDataSource, useValue: data }] });
    store = TestBed.inject(BuilderStore);
    store.autosaveDelayMs = 50;
    store.load('site-1');
    store.selectSection('s-canvas');
  }

  beforeEach(() => {
    localStorage.clear();
    TestBed.resetTestingModule();
  });

  it('switches to the canvas when a canvas section is selected and loads the plan usage', () => {
    setup(siteWith(2, 1));
    expect(store.canvasSection()?.id).toBe('s-canvas');
    expect(store.canvas()?.objects).toHaveLength(2);
    expect(data.usageCalls).toBeGreaterThan(0);
    expect(store.objectPlanName()).toBe('Free');
    expect(store.objectLimit()).toBe(400);
    expect(store.siteObjectCount()).toBe(3); // all pages count
  });

  it('adds, moves and deletes objects, updating selection and the counter', () => {
    setup(siteWith(0));

    const id = store.addCanvasObject('button', { x: 300, y: 200 })!;
    expect(store.selectedObjectId()).toBe(id);
    expect(store.siteObjectCount()).toBe(1);
    expect(store.dirtyPageIds().has('page-home')).toBe(true);

    store.updateCanvasObject(id, { x: 10, y: 20 });
    expect(store.selectedObject()).toMatchObject({ x: 10, y: 20 });

    store.updateCanvasObject(id, { x: 99999 }); // kept inside the canvas
    expect(store.selectedObject()!.x + store.selectedObject()!.width).toBeLessThanOrEqual(1200);

    store.removeCanvasObject(id);
    expect(store.selectedObjectId()).toBeNull();
    expect(store.siteObjectCount()).toBe(0);
    store.undo();
    expect(store.siteObjectCount()).toBe(1);
  });

  it('persists objects through the existing save flow and refreshes the usage', async () => {
    setup(siteWith(0));
    store.addCanvasObject('heading');
    store.addCanvasObject('checkbox');
    const calls = data.usageCalls;

    expect(await store.flush()).toBe(true);

    const saved = data.saveCalls.at(-1)!.sections.find(s => s.id === 's-canvas')!;
    expect((saved.props as { objects: CanvasObjectDto[] }).objects.map(o => o.type)).toEqual(['heading', 'checkbox']);
    expect(data.usageCalls).toBe(calls + 1);
    expect(store.saveState()).toBe('saved');
  });

  it('blocks add, duplicate and paste at the plan limit and explains why', () => {
    setup(siteWith(2, 1));
    data.objectLimit = 3;
    store.loadCanvasUsage();
    expect(store.objectLimitReached()).toBe(true);

    expect(store.addCanvasObject('note')).toBeNull();
    expect(store.objectNotice()).toContain('límite de 3 objetos');
    const first = store.canvas()!.objects[0];
    expect(store.duplicateCanvasObject(first)).toBeNull(); // duplicate and paste share this path
    expect(store.siteObjectCount()).toBe(3);

    // Deleting frees a slot.
    store.removeCanvasObject(first.id);
    expect(store.canAddObjects(1)).toBe(true);
    expect(store.addCanvasObject('note')).not.toBeNull();
  });

  it('lets an over-limit site (plan downgrade) edit and delete but not add', () => {
    setup(siteWith(5));
    data.objectLimit = 3;
    store.loadCanvasUsage();
    const o = store.canvas()!.objects[0];

    store.updateCanvasObject(o.id, { x: 500 });
    expect(store.selectedObject() ?? store.canvas()!.objects[0]).toMatchObject({ x: 500 });
    expect(store.addCanvasObject('text')).toBeNull();
    store.removeCanvasObject(o.id);
    expect(store.siteObjectCount()).toBe(4);
  });

  it('does not duplicate a canvas section over the limit, and gives copies new object ids', () => {
    setup(siteWith(2));
    store.duplicateSection('s-canvas');
    const canvases = store.sections().filter(s => s.type === 'canvas');
    expect(canvases).toHaveLength(2);
    const ids = canvases.flatMap(s => (s.props as { objects: CanvasObjectDto[] }).objects.map(o => o.id));
    expect(new Set(ids).size).toBe(4);

    data.objectLimit = 5;
    store.loadCanvasUsage();
    store.duplicateSection(canvases[0].id);
    expect(store.sections().filter(s => s.type === 'canvas')).toHaveLength(2);
    expect(store.objectNotice()).toBeTruthy();
  });

  it('shows the API rejection (403) when the server limit is lower than the editor knew', async () => {
    setup(siteWith(0));
    store.addCanvasObject('rectangle');
    store.addCanvasObject('rectangle');
    data.objectLimit = 1; // e.g. another tab used the quota

    expect(await store.flush()).toBe(false);
    expect(store.objectNotice()).toContain('límite de objetos');
    expect(store.objectLimit()).toBe(1);
    expect(store.saveState()).toBe('error');
  });
});
