import { CANVAS_OBJECT_TYPES, CanvasObjectDto } from '../../../core/models';
import {
  STENCILS,
  countSiteObjects,
  createCanvasObject,
  emptyCanvas,
  filterStencils,
  moveObject,
  resizeObject,
  sanitizeCanvasProps,
  toCanvasPoint
} from './canvas-model';
import { makePage, makeSection } from '../testing/fake-builder-data-source';

const canvas = { width: 1200, height: 600 };

function obj(over: Partial<CanvasObjectDto> = {}): CanvasObjectDto {
  return {
    id: '11111111-1111-4111-8111-111111111111',
    type: 'rectangle',
    x: 100,
    y: 100,
    width: 200,
    height: 100,
    rotation: 0,
    z: 0,
    strokeWidth: 0,
    opacity: 1,
    radius: 0,
    fontSize: 16,
    ...over
  };
}

describe('canvas-model', () => {
  it('offers the 12 stencils and filters them by name, English keyword and category', () => {
    expect([...STENCILS.map(s => s.type)].sort()).toEqual([...CANVAS_OBJECT_TYPES].sort());
    expect(STENCILS).toHaveLength(12);
    expect(filterStencils('boton', 'all').map(s => s.type)).toContain('button'); // accent-insensitive
    expect(filterStencils('text area', 'all').map(s => s.type)).toContain('textarea');
    expect(filterStencils('', 'controls').every(s => s.category === 'controls')).toBe(true);
    expect(filterStencils('zzz', 'all')).toEqual([]);
  });

  it('converts pointer positions to canvas coordinates with zoom and scroll', () => {
    // The bounding rect already includes scroll offsets; only the zoom is undone.
    expect(toCanvasPoint(300, 250, { left: 100, top: 50 }, 1)).toEqual({ x: 200, y: 200 });
    expect(toCanvasPoint(300, 250, { left: 100, top: 50 }, 0.5)).toEqual({ x: 400, y: 400 });
    expect(toCanvasPoint(300, 250, { left: 100, top: 50 }, 2)).toEqual({ x: 100, y: 100 });
    // Scrolled container: the artboard's rect moved up/left by the scroll amount.
    expect(toCanvasPoint(300, 250, { left: -200, top: -350 }, 0.5)).toEqual({ x: 1000, y: 1200 });
  });

  it('moves objects by canvas deltas and keeps them inside the canvas', () => {
    expect(moveObject(obj(), 50, -20, canvas)).toMatchObject({ x: 150, y: 80 });
    expect(moveObject(obj(), 5000, 5000, canvas)).toMatchObject({ x: 1000, y: 500 });
    expect(moveObject(obj(), -500, -500, canvas)).toMatchObject({ x: 0, y: 0 });
  });

  it('resizes from a handle keeping the opposite edge and the minimum size', () => {
    expect(resizeObject(obj(), 'se', 40, 20, canvas)).toMatchObject({ x: 100, y: 100, width: 240, height: 120 });
    expect(resizeObject(obj(), 'nw', 40, 20, canvas)).toMatchObject({ x: 140, y: 120, width: 160, height: 80 });
    expect(resizeObject(obj(), 'w', 1000, 0, canvas)).toMatchObject({ x: 296, width: 4 });
    expect(resizeObject(obj(), 'e', 5000, 0, canvas)).toMatchObject({ x: 100, width: 1100 });
  });

  it('creates an object centered on the drop point, clamped to the canvas', () => {
    const c = emptyCanvas();
    const o = createCanvasObject('button', c, { x: 600, y: 300 });
    expect(o.x + o.width / 2).toBeCloseTo(600, 0);
    expect(o.y + o.height / 2).toBeCloseTo(300, 0);
    const corner = createCanvasObject('rectangle', c, { x: 1199, y: 599 });
    expect(corner.x + corner.width).toBeLessThanOrEqual(1200);
    expect(corner.y + corner.height).toBeLessThanOrEqual(600);
  });

  it('sanitizes untrusted props: unknown types, bad ids, unsafe links and markup are dropped', () => {
    const clean = sanitizeCanvasProps({
      width: 99999,
      height: 400,
      background: 'url(javascript:x)',
      objects: [
        obj({ type: 'link', text: '<b>Hola</b>', href: 'javascript:alert(1)' } as Partial<CanvasObjectDto>),
        { ...obj(), id: 'not-a-guid' },
        { ...obj({ id: '22222222-2222-4222-8222-222222222222' }), type: 'iframe' },
        { ...obj({ id: '33333333-3333-4333-8333-333333333333', opacity: 7, fill: 'red;}' }), extra: '<script>' }
      ]
    });
    expect(clean.width).toBe(1920);
    expect(clean.background).toBeUndefined();
    expect(clean.objects).toHaveLength(2);
    expect(clean.objects[0].text).toBe('Hola');
    expect(clean.objects[0].href).toBeUndefined();
    expect(clean.objects[1].opacity).toBe(1);
    expect(clean.objects[1].fill).toBeUndefined();
    expect('extra' in clean.objects[1]).toBe(false);
  });

  it('counts the objects of every canvas section of every page', () => {
    const pages = [
      makePage('a', [makeSection('c1', 'canvas', { objects: [obj(), obj()] }), makeSection('h', 'hero', {})]),
      makePage('b', [makeSection('c2', 'canvas', { objects: [obj()] })])
    ];
    expect(countSiteObjects(pages)).toBe(3);
  });
});
