/**
 * Canvas (Stencils) model: pure functions shared by the store, the editor and the preview.
 *
 * A canvas is a `canvas` section whose props hold a fixed design size and positioned objects
 * (CanvasPropsDto). Coordinates are px of that design size; the editor shows it with a zoom
 * factor and the published page scales it to the screen. The API validates the same rules
 * (Sites CanvasContent) and is authoritative; these helpers keep the editor within them.
 */

import {
  CANVAS_OBJECT_TYPES,
  CanvasObjectDto,
  CanvasObjectType,
  CanvasPropsDto,
  PageDto,
  SectionDto
} from '../../../core/models';
import { sanitizePlainText, sanitizeSafeUrl } from '../../../core/utils/sanitizer.util';
import { newId } from '../utils/ids';

export const CANVAS_RULES = {
  defaultWidth: 1200,
  defaultHeight: 600,
  minWidth: 320,
  maxWidth: 1920,
  minHeight: 100,
  maxHeight: 6000,
  minSize: 4,
  maxObjects: 1000,
  maxText: 1000,
  maxOptions: 20,
  maxOptionLength: 80
} as const;

export const ZOOM_LEVELS = [0.25, 0.5, 0.75, 1, 1.25, 1.5, 2] as const;
export const MIN_ZOOM = ZOOM_LEVELS[0];
export const MAX_ZOOM = ZOOM_LEVELS[ZOOM_LEVELS.length - 1];

export type StencilCategory = 'basic' | 'text' | 'controls';

export interface Stencil {
  type: CanvasObjectType;
  label: string;
  /** Extra search terms (the English stencil names included). */
  keywords: string[];
  icon: string;
  category: StencilCategory;
  defaults: () => Omit<CanvasObjectDto, 'id' | 'x' | 'y' | 'z'>;
}

export const STENCIL_CATEGORIES: { id: StencilCategory | 'all'; label: string }[] = [
  { id: 'all', label: 'Todos' },
  { id: 'basic', label: 'Formas' },
  { id: 'text', label: 'Texto' },
  { id: 'controls', label: 'Controles' }
];

const base = { rotation: 0, strokeWidth: 0, opacity: 1, radius: 0, fontSize: 16 };

export const STENCILS: readonly Stencil[] = [
  {
    type: 'rectangle', label: 'Rectángulo', keywords: ['rectangle', 'caja', 'forma'], icon: 'pi pi-stop', category: 'basic',
    defaults: () => ({ ...base, type: 'rectangle', width: 200, height: 120, fill: '#e2e8f0', stroke: '#94a3b8', strokeWidth: 1, radius: 4 })
  },
  {
    type: 'note', label: 'Nota', keywords: ['note', 'post-it', 'sticky'], icon: 'pi pi-file-edit', category: 'basic',
    defaults: () => ({ ...base, type: 'note', width: 180, height: 140, text: 'Escribe una nota', fill: '#fef08a', color: '#422006', fontSize: 15 })
  },
  {
    type: 'heading', label: 'Título', keywords: ['heading', 'encabezado', 'h2'], icon: 'pi pi-align-left', category: 'text',
    defaults: () => ({ ...base, type: 'heading', width: 420, height: 56, text: 'Título de la sección', color: '#0f172a', fontSize: 32 })
  },
  {
    type: 'text', label: 'Texto', keywords: ['text', 'párrafo', 'parrafo'], icon: 'pi pi-align-justify', category: 'text',
    defaults: () => ({ ...base, type: 'text', width: 360, height: 72, text: 'Escribe aquí tu texto.', color: '#334155' })
  },
  {
    type: 'label', label: 'Etiqueta', keywords: ['label', 'rótulo', 'rotulo'], icon: 'pi pi-tag', category: 'text',
    defaults: () => ({ ...base, type: 'label', width: 160, height: 28, text: 'Etiqueta', color: '#475569', fontSize: 14 })
  },
  {
    type: 'link', label: 'Enlace', keywords: ['link', 'url', 'vínculo'], icon: 'pi pi-link', category: 'text',
    defaults: () => ({ ...base, type: 'link', width: 180, height: 28, text: 'Ver más', href: '#', color: '#4f46e5' })
  },
  {
    type: 'button', label: 'Botón', keywords: ['button', 'cta', 'acción'], icon: 'pi pi-box', category: 'controls',
    defaults: () => ({ ...base, type: 'button', width: 160, height: 44, text: 'Botón', href: '#', fill: '#4f46e5', color: '#ffffff', radius: 8 })
  },
  {
    type: 'select', label: 'Lista desplegable', keywords: ['select', 'dropdown', 'combo'], icon: 'pi pi-chevron-circle-down', category: 'controls',
    defaults: () => ({ ...base, type: 'select', width: 220, height: 40, text: 'Selecciona una opción', options: ['Opción 1', 'Opción 2', 'Opción 3'], fill: '#ffffff', radius: 6 })
  },
  {
    type: 'checkbox', label: 'Casilla', keywords: ['checkbox', 'check', 'verificación'], icon: 'pi pi-check-square', category: 'controls',
    defaults: () => ({ ...base, type: 'checkbox', width: 220, height: 32, text: 'Acepto los términos', checked: false, color: '#334155' })
  },
  {
    type: 'radio', label: 'Opción única', keywords: ['radio', 'opciones'], icon: 'pi pi-circle', category: 'controls',
    defaults: () => ({ ...base, type: 'radio', width: 220, height: 96, text: 'Elige una opción', options: ['Opción A', 'Opción B'], checked: false, color: '#334155' })
  },
  {
    type: 'textarea', label: 'Área de texto', keywords: ['text area', 'textarea', 'mensaje'], icon: 'pi pi-pen-to-square', category: 'controls',
    defaults: () => ({ ...base, type: 'textarea', width: 320, height: 120, text: 'Escribe tu mensaje', fill: '#ffffff', radius: 6 })
  },
  {
    type: 'text-input', label: 'Campo de texto', keywords: ['text input', 'input', 'campo'], icon: 'pi pi-minus', category: 'controls',
    defaults: () => ({ ...base, type: 'text-input', width: 260, height: 40, text: 'Tu nombre', fill: '#ffffff', radius: 6 })
  }
];

export function getStencil(type: string): Stencil | null {
  return STENCILS.find(s => s.type === type) ?? null;
}

export function isCanvasObjectType(value: unknown): value is CanvasObjectType {
  return typeof value === 'string' && (CANVAS_OBJECT_TYPES as readonly string[]).includes(value);
}

/** Stencils matching the search text (label, type or keywords, accent-insensitive) and category. */
export function filterStencils(query: string, category: StencilCategory | 'all' = 'all'): Stencil[] {
  const q = normalize(query.trim());
  return STENCILS.filter(
    s =>
      (category === 'all' || s.category === category) &&
      (!q || [s.label, s.type, ...s.keywords].some(term => normalize(term).includes(q)))
  );
}

// ---------------------------------------------------------------------------
// Geometry
// ---------------------------------------------------------------------------

export interface Point {
  x: number;
  y: number;
}

/**
 * Converts a pointer position to canvas coordinates. `rect` is the on-screen box of the
 * (scaled) artboard, from getBoundingClientRect(): it already reflects page and container
 * scroll and the CSS scale, so only the zoom has to be undone.
 */
export function toCanvasPoint(clientX: number, clientY: number, rect: { left: number; top: number }, zoom: number): Point {
  const z = zoom > 0 ? zoom : 1;
  return { x: round((clientX - rect.left) / z), y: round((clientY - rect.top) / z) };
}

/** Keeps the object within the canvas: size first, then position. */
export function clampObject(obj: CanvasObjectDto, canvas: Pick<CanvasPropsDto, 'width' | 'height'>): CanvasObjectDto {
  const width = clamp(obj.width, CANVAS_RULES.minSize, canvas.width);
  const height = clamp(obj.height, CANVAS_RULES.minSize, canvas.height);
  return {
    ...obj,
    width: round(width),
    height: round(height),
    x: round(clamp(obj.x, 0, canvas.width - width)),
    y: round(clamp(obj.y, 0, canvas.height - height))
  };
}

/** Moves by a delta in canvas units (divide screen deltas by the zoom first). */
export function moveObject(obj: CanvasObjectDto, dx: number, dy: number, canvas: Pick<CanvasPropsDto, 'width' | 'height'>): CanvasObjectDto {
  return clampObject({ ...obj, x: obj.x + dx, y: obj.y + dy }, canvas);
}

export type ResizeHandle = 'n' | 's' | 'e' | 'w' | 'ne' | 'nw' | 'se' | 'sw';
export const RESIZE_HANDLES: readonly ResizeHandle[] = ['nw', 'n', 'ne', 'e', 'se', 's', 'sw', 'w'];

/**
 * Resizes from a handle by a delta in canvas units. The opposite edge stays fixed; the result
 * keeps the minimum size and stays inside the canvas.
 */
export function resizeObject(
  start: CanvasObjectDto,
  handle: ResizeHandle,
  dx: number,
  dy: number,
  canvas: Pick<CanvasPropsDto, 'width' | 'height'>
): CanvasObjectDto {
  const min = CANVAS_RULES.minSize;
  let left = start.x;
  let top = start.y;
  let right = start.x + start.width;
  let bottom = start.y + start.height;

  if (handle.includes('w')) left = clamp(left + dx, 0, right - min);
  if (handle.includes('e')) right = clamp(right + dx, left + min, canvas.width);
  if (handle.includes('n')) top = clamp(top + dy, 0, bottom - min);
  if (handle.includes('s')) bottom = clamp(bottom + dy, top + min, canvas.height);

  return clampObject({ ...start, x: left, y: top, width: right - left, height: bottom - top }, canvas);
}

// ---------------------------------------------------------------------------
// Objects
// ---------------------------------------------------------------------------

/**
 * New object from a stencil. With `at` it is centered on that canvas point (a drop), otherwise
 * it is placed near the top left, cascading so consecutive clicks do not overlap exactly.
 */
export function createCanvasObject(type: CanvasObjectType, canvas: CanvasPropsDto, at?: Point): CanvasObjectDto {
  const stencil = getStencil(type) ?? STENCILS[0];
  const defaults = stencil.defaults();
  const cascade = (canvas.objects.length % 10) * 16;
  const x = at ? at.x - defaults.width / 2 : 40 + cascade;
  const y = at ? at.y - defaults.height / 2 : 40 + cascade;
  return clampObject({ ...defaults, id: newId(), x, y, z: nextZ(canvas.objects) }, canvas);
}

/** Copy placed slightly below and right of the source, with a new id, in front of the rest. */
export function copyCanvasObject(source: CanvasObjectDto, canvas: CanvasPropsDto, offset = 16): CanvasObjectDto {
  return clampObject(
    { ...structuredClone(source), id: newId(), x: source.x + offset, y: source.y + offset, z: nextZ(canvas.objects) },
    canvas
  );
}

export function nextZ(objects: CanvasObjectDto[]): number {
  return objects.reduce((max, o) => Math.max(max, o.z), -1) + 1;
}

/** Objects sorted for rendering (back to front). */
export function byZ(objects: CanvasObjectDto[]): CanvasObjectDto[] {
  return [...objects].sort((a, b) => a.z - b.z);
}

export function objectLabel(obj: CanvasObjectDto): string {
  const name = getStencil(obj.type)?.label ?? obj.type;
  return obj.text ? `${name}: ${obj.text.slice(0, 40)}` : name;
}

// ---------------------------------------------------------------------------
// Props & counting
// ---------------------------------------------------------------------------

/** Default props of a new canvas section. */
export function emptyCanvas(): CanvasPropsDto {
  return { width: CANVAS_RULES.defaultWidth, height: CANVAS_RULES.defaultHeight, background: '#ffffff', objects: [] };
}

/**
 * Canvas props from untrusted data (server response, local draft): known keys only, numbers in
 * range, plain text, safe links and hex colors. Invalid objects are dropped.
 */
export function sanitizeCanvasProps(raw: unknown): CanvasPropsDto {
  const src = isRecord(raw) ? raw : {};
  const width = clamp(num(src['width'], CANVAS_RULES.defaultWidth), CANVAS_RULES.minWidth, CANVAS_RULES.maxWidth);
  const height = clamp(num(src['height'], CANVAS_RULES.defaultHeight), CANVAS_RULES.minHeight, CANVAS_RULES.maxHeight);
  const canvas: CanvasPropsDto = { width, height, objects: [] };
  const background = hex(src['background']);
  if (background) canvas.background = background;

  const seen = new Set<string>();
  const items = Array.isArray(src['objects']) ? src['objects'].slice(0, CANVAS_RULES.maxObjects) : [];
  items.forEach((item, index) => {
    if (!isRecord(item) || !isCanvasObjectType(item['type'])) return;
    const id = typeof item['id'] === 'string' && GUID.test(item['id']) ? item['id'].toLowerCase() : null;
    if (!id || seen.has(id)) return;
    seen.add(id);

    const obj: CanvasObjectDto = clampObject(
      {
        id,
        type: item['type'],
        x: num(item['x'], 0),
        y: num(item['y'], 0),
        width: num(item['width'], 100),
        height: num(item['height'], 40),
        rotation: clamp(num(item['rotation'], 0), -360, 360),
        z: Math.round(clamp(num(item['z'], index), 0, 100_000)),
        strokeWidth: clamp(num(item['strokeWidth'], 0), 0, 20),
        opacity: clamp(num(item['opacity'], 1), 0, 1),
        radius: clamp(num(item['radius'], 0), 0, 500),
        fontSize: clamp(num(item['fontSize'], 16), 8, 120)
      },
      canvas
    );
    for (const key of ['fill', 'stroke', 'color'] as const) {
      const color = hex(item[key]);
      if (color) obj[key] = color;
    }
    if (typeof item['text'] === 'string') obj.text = sanitizePlainText(item['text'], CANVAS_RULES.maxText);
    if ((obj.type === 'link' || obj.type === 'button') && typeof item['href'] === 'string') {
      const href = sanitizeSafeUrl(item['href'], '');
      if (href) obj.href = href;
    }
    if ((obj.type === 'select' || obj.type === 'radio') && Array.isArray(item['options'])) {
      obj.options = item['options']
        .filter((o): o is string => typeof o === 'string')
        .slice(0, CANVAS_RULES.maxOptions)
        .map(o => sanitizePlainText(o, CANVAS_RULES.maxOptionLength));
    }
    if ((obj.type === 'checkbox' || obj.type === 'radio') && typeof item['checked'] === 'boolean') obj.checked = item['checked'];
    canvas.objects.push(obj);
  });
  return canvas;
}

/** Number of objects stored in canvas props (without validating them). */
export function countPropsObjects(props: unknown): number {
  return isRecord(props) && Array.isArray(props['objects']) ? props['objects'].length : 0;
}

export function countSectionObjects(sections: readonly SectionDto[]): number {
  return sections.reduce((sum, s) => sum + (s.type === 'canvas' ? countPropsObjects(s.props) : 0), 0);
}

/** Objects of every page of the site: what ObjectsPerWebsite counts. */
export function countSiteObjects(pages: readonly PageDto[]): number {
  return pages.reduce((sum, p) => sum + countSectionObjects(p.sections ?? []), 0);
}

// ---------------------------------------------------------------------------
// helpers
// ---------------------------------------------------------------------------

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const HEX = /^#(?:[0-9a-f]{3}|[0-9a-f]{6})$/i;

function isRecord(value: unknown): value is Record<string, unknown> {
  return !!value && typeof value === 'object' && !Array.isArray(value);
}

function num(value: unknown, fallback: number): number {
  return typeof value === 'number' && Number.isFinite(value) ? value : fallback;
}

function hex(value: unknown): string | undefined {
  return typeof value === 'string' && HEX.test(value.trim()) ? value.trim().toLowerCase() : undefined;
}

export function clamp(value: number, min: number, max: number): number {
  return Math.min(Math.max(value, min), Math.max(min, max));
}

function round(value: number): number {
  return Math.round(value * 10) / 10;
}

function normalize(value: string): string {
  return value.normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase();
}
