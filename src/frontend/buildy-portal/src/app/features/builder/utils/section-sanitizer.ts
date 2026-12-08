/**
 * Builder-side sanitization of user content (Tarea 9 + Tarea 15 parte B).
 *
 * Applied before sending sections to the server and when restoring a local draft
 * (localStorage is untrusted input). The preview never injects HTML: the shared
 * renderer uses Angular interpolation and sanitizeSafeUrl, and this module makes sure
 * that what gets saved only contains plain text, safe URLs, hex colors and simple
 * CSS values. The server still sanitizes again (docs/sites/api.md).
 */

import { SectionDto, SectionStylesDto } from '../../../core/models';
import { sanitizePlainText, sanitizeSafeUrl } from '../../../core/utils/sanitizer.util';
import { FieldDef, TEXT_MAX, getSectionSchema, normalizeListItems } from '../schema/section-schema';
import { sanitizeCanvasProps } from '../canvas-editor/canvas-model';

const HEX_COLOR = /^#[0-9a-f]{6}$/i;
const CSS_SPACING = /^(-?\d+(\.\d+)?(rem|px|em|%)?\s*){1,4}$/;
const SAFE_CSS_VALUE = /^[#\w\s.,%()-]{0,120}$/;
const MAX_UNKNOWN_DEPTH = 3;

export function isHexColor(value: unknown): value is string {
  return typeof value === 'string' && HEX_COLOR.test(value);
}

export function sanitizeImageUrl(value: unknown): string {
  if (typeof value !== 'string') return '';
  const safe = sanitizeSafeUrl(value, '');
  if (!safe) return '';
  if (safe.startsWith('/') && !safe.startsWith('//')) return safe;
  return /^https?:\/\//i.test(safe) ? safe : '';
}

export function sanitizeField(field: FieldDef, value: unknown): string | undefined {
  if (value === undefined || value === null) return undefined;
  const max = field.maxLength ?? TEXT_MAX;
  switch (field.kind) {
    case 'color':
      return isHexColor(value) ? value.toLowerCase() : undefined;
    case 'url':
      return typeof value === 'string' ? sanitizeSafeUrl(value, '').slice(0, max) : undefined;
    case 'image':
      return sanitizeImageUrl(value).slice(0, max);
    case 'phone':
      return typeof value === 'string' ? value.replace(/[^\d+\s()-]/g, '').trim().slice(0, max) : undefined;
    default:
      return sanitizePlainText(value, max);
  }
}

function sanitizeUnknown(value: unknown, depth = 0): unknown {
  if (typeof value === 'string') return sanitizePlainText(value);
  if (typeof value === 'number' || typeof value === 'boolean') return value;
  if (depth >= MAX_UNKNOWN_DEPTH) return undefined;
  if (Array.isArray(value)) {
    return value.map(v => sanitizeUnknown(v, depth + 1)).filter(v => v !== undefined);
  }
  if (value && typeof value === 'object') {
    const out: Record<string, unknown> = {};
    for (const [k, v] of Object.entries(value as Record<string, unknown>)) {
      const clean = sanitizeUnknown(v, depth + 1);
      if (clean !== undefined) out[k] = clean;
    }
    return out;
  }
  return undefined;
}

export function sanitizeStyles(styles: SectionStylesDto | undefined | null): SectionStylesDto {
  const out: Record<string, unknown> = {};
  for (const [key, value] of Object.entries(styles ?? {})) {
    if (key === 'backgroundColor') {
      if (isHexColor(value)) out[key] = value.toLowerCase();
    } else if (key === 'padding' || key === 'margin') {
      if (typeof value === 'string' && CSS_SPACING.test(value.trim())) out[key] = value.trim();
    } else if (key === 'backgroundImage') {
      // Background images are not editable in the builder: drop anything that is not a plain safe URL.
      const url = sanitizeImageUrl(value);
      if (url) out[key] = url;
    } else if (typeof value === 'number' && Number.isFinite(value)) {
      out[key] = value;
    } else if (
      typeof value === 'string' &&
      SAFE_CSS_VALUE.test(value) &&
      !/url\s*\(|expression\s*\(/i.test(value)
    ) {
      out[key] = value;
    }
  }
  return out as SectionStylesDto;
}

export function sanitizeSection(section: SectionDto, pageId: string, order: number): SectionDto | null {
  const schema = getSectionSchema(section?.type);
  if (!schema) return null;

  const rawProps = section.props && typeof section.props === 'object' ? section.props : {};

  // Canvas objects have their own strict shape (known keys, ranges, ids): see canvas-model.ts.
  if (section.type === 'canvas') {
    return {
      ...section,
      pageId,
      order,
      name: section.name ? sanitizePlainText(section.name, 80) : undefined,
      props: { ...sanitizeCanvasProps(rawProps) },
      styles: sanitizeStyles(section.styles),
      components: [],
      isVisible: section.isVisible !== false
    };
  }

  const props: Record<string, unknown> = {};
  const handled = new Set<string>();

  for (const field of schema.fields) {
    handled.add(field.key);
    const clean = sanitizeField(field, rawProps[field.key]);
    if (clean !== undefined) props[field.key] = clean;
  }

  for (const list of schema.lists) {
    handled.add(list.key);
    if (rawProps[list.key] === undefined) continue;
    props[list.key] = normalizeListItems(rawProps[list.key], list)
      .slice(0, list.maxItems)
      .map(item => {
        const cleanItem: Record<string, string> = {};
        for (const field of list.fields) {
          const clean = sanitizeField(field, item[field.key]);
          if (clean !== undefined) cleanItem[field.key] = clean;
        }
        return cleanItem;
      });
  }

  // Props the builder does not edit (e.g. extra template keys) are preserved as plain data.
  for (const [key, value] of Object.entries(rawProps)) {
    if (handled.has(key)) continue;
    const clean = sanitizeUnknown(value);
    if (clean !== undefined) props[key] = clean;
  }

  return {
    ...section,
    pageId,
    order,
    name: section.name ? sanitizePlainText(section.name, 80) : undefined,
    props,
    styles: sanitizeStyles(section.styles),
    components: Array.isArray(section.components) ? section.components : [],
    isVisible: section.isVisible !== false
  };
}

export function sanitizeSections(sections: unknown, pageId: string): SectionDto[] {
  if (!Array.isArray(sections)) return [];
  const out: SectionDto[] = [];
  for (const raw of sections) {
    if (!raw || typeof raw !== 'object' || typeof (raw as SectionDto).id !== 'string') continue;
    const clean = sanitizeSection(raw as SectionDto, pageId, out.length);
    if (clean) out.push(clean);
  }
  return out;
}
