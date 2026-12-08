/**
 * SEO warnings for the editor (Tarea 12). Mirrors the backend rules in
 * Modules/Sites/Application/Seo/SeoRules.cs (same thresholds and codes), so the portal can warn
 * while typing and GET /api/sites/websites/{id}/seo/report returns the same list.
 */
import { PageDto } from '../models';

export const SEO_LIMITS = {
  maxTitle: 120,
  maxDescription: 320,
  maxKeywords: 500,
  recommendedTitleMin: 10,
  recommendedTitleMax: 60,
  recommendedDescriptionMin: 50,
  recommendedDescriptionMax: 160
} as const;

/** Paths the public site already uses; a page cannot take them (SlugHelper.ReservedPageSlugs). */
export const RESERVED_PAGE_SLUGS = ['api', 'health', 'alive', 'openapi', 'media', 'forms', 'sitemap', 'robots', 'favicon'];

const SLUG_PATTERN = /^[a-z0-9]+(?:-[a-z0-9]+)*$/;

export type SeoSeverity = 'error' | 'warning' | 'info';

export interface SeoWarning {
  code: string;
  severity: SeoSeverity;
  pageId: string;
  pageTitle: string;
  field: 'seoTitle' | 'seoDescription' | 'slug' | 'noIndex' | 'alt' | 'ogImage' | 'keywords';
  message: string;
  sectionId?: string;
}

/** The values being edited for one page (the form), defaulting to the saved page. */
export interface PageSeoDraft {
  slug: string;
  seoTitle: string;
  seoDescription: string;
  keywords: string;
  noIndex: boolean;
  ogImageUrl: string;
}

export function draftFromPage(page: PageDto): PageSeoDraft {
  return {
    slug: page.slug ?? '',
    seoTitle: page.seo?.title ?? '',
    seoDescription: page.seo?.description ?? '',
    keywords: (page.seo?.keywords ?? []).join(', '),
    noIndex: !!page.seo?.noIndex,
    ogImageUrl: page.seo?.ogImageUrl ?? ''
  };
}

export function keywordsToList(keywords: string): string[] {
  const seen = new Set<string>();
  return keywords
    .split(',')
    .map(k => k.trim())
    .filter(k => k.length > 0 && !seen.has(k.toLowerCase()) && seen.add(k.toLowerCase()));
}

/** Same normalization as the API (SlugHelper.Normalize): lowercase ASCII words joined by hyphens. */
export function normalizeSlug(value: string): string {
  return value
    .trim()
    .toLowerCase()
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '')
    .slice(0, 63)
    .replace(/-+$/g, '');
}

export function isValidOgImageUrl(url: string): boolean {
  const value = url.trim();
  if (!value) return true;
  if (value.length > 500) return false;
  if (value.startsWith('/') && !value.startsWith('//')) return true;
  try {
    return new URL(value).protocol === 'https:';
  } catch {
    return false;
  }
}

/**
 * Warnings for every page. `drafts` (by page id) holds unsaved form values so the editor warns
 * while typing; pages without a draft use their saved values.
 */
export function analyzeSeo(pages: PageDto[], drafts: Record<string, PageSeoDraft> = {}): SeoWarning[] {
  const effective = pages.map(page => ({ page, draft: drafts[page.id] ?? draftFromPage(page) }));
  const warnings: SeoWarning[] = [];

  const count = (values: string[]) =>
    values.reduce((map, v) => map.set(v, (map.get(v) ?? 0) + 1), new Map<string, number>());
  const slugCounts = count(effective.map(e => (e.page.isHome ? '' : normalizeSlug(e.draft.slug))));
  const titleCounts = count(
    effective.map(e => (e.draft.seoTitle.trim() || e.page.title).trim().toLowerCase()).filter(t => t.length > 0)
  );

  for (const { page, draft } of effective) {
    const add = (code: string, severity: SeoSeverity, field: SeoWarning['field'], message: string, sectionId?: string) =>
      warnings.push({ code, severity, pageId: page.id, pageTitle: page.title, field, message, sectionId });

    const title = draft.seoTitle.trim();
    if (!title) {
      add('title.missing', 'warning', 'seoTitle', 'Falta el título SEO; se usará el título de la página.');
    } else if (title.length > SEO_LIMITS.maxTitle) {
      add('title.overLimit', 'error', 'seoTitle', `El título SEO no puede superar ${SEO_LIMITS.maxTitle} caracteres.`);
    } else if (title.length > SEO_LIMITS.recommendedTitleMax) {
      add('title.tooLong', 'warning', 'seoTitle', `El título SEO tiene ${title.length} caracteres; los buscadores muestran unos ${SEO_LIMITS.recommendedTitleMax}.`);
    } else if (title.length < SEO_LIMITS.recommendedTitleMin) {
      add('title.tooShort', 'info', 'seoTitle', 'El título SEO es muy corto; describe mejor la página.');
    }

    const effectiveTitle = (title || page.title).trim().toLowerCase();
    if (effectiveTitle && (titleCounts.get(effectiveTitle) ?? 0) > 1) {
      add('title.duplicate', 'warning', 'seoTitle', 'Otra página tiene el mismo título SEO.');
    }

    const description = draft.seoDescription.trim();
    if (!description) {
      add('description.missing', 'warning', 'seoDescription', 'Falta la meta descripción.');
    } else if (description.length > SEO_LIMITS.maxDescription) {
      add('description.overLimit', 'error', 'seoDescription', `La meta descripción no puede superar ${SEO_LIMITS.maxDescription} caracteres.`);
    } else if (description.length > SEO_LIMITS.recommendedDescriptionMax) {
      add('description.tooLong', 'warning', 'seoDescription', `La meta descripción tiene ${description.length} caracteres; se recomienda un máximo de ${SEO_LIMITS.recommendedDescriptionMax}.`);
    } else if (description.length < SEO_LIMITS.recommendedDescriptionMin) {
      add('description.tooShort', 'info', 'seoDescription', `La meta descripción es corta; se recomiendan al menos ${SEO_LIMITS.recommendedDescriptionMin} caracteres.`);
    }

    if (draft.keywords.length > SEO_LIMITS.maxKeywords) {
      add('keywords.overLimit', 'error', 'keywords', `Las palabras clave no pueden superar ${SEO_LIMITS.maxKeywords} caracteres.`);
    }

    if (!page.isHome) {
      const slug = normalizeSlug(draft.slug);
      if (!slug || !SLUG_PATTERN.test(slug) || RESERVED_PAGE_SLUGS.includes(slug)) {
        add('slug.invalid', 'error', 'slug', 'La URL debe tener letras, números o guiones y no puede ser una ruta reservada.');
      } else if ((slugCounts.get(slug) ?? 0) > 1) {
        add('slug.duplicate', 'error', 'slug', 'Otra página usa la misma URL.');
      }
    }

    if (!isValidOgImageUrl(draft.ogImageUrl)) {
      add('ogImage.invalid', 'error', 'ogImage', 'La imagen para redes debe ser una URL https o una ruta del sitio.');
    }

    if (page.isHome && draft.noIndex) {
      add('home.noIndex', 'warning', 'noIndex', 'La página de inicio está marcada como no indexable: el sitio no aparecerá en buscadores.');
    }

    for (const section of [...(page.sections ?? [])].filter(s => s.isVisible !== false).sort((a, b) => a.order - b.order)) {
      const props = section.props ?? {};
      if (section.type === 'image' && hasText(props['imageUrl']) && !hasText(props['alt'])) {
        add('image.altMissing', 'warning', 'alt', 'La imagen no tiene texto alternativo.', section.id);
      }

      if (section.type === 'gallery' && Array.isArray(props['items'])) {
        (props['items'] as Record<string, unknown>[]).forEach((item, index) => {
          if (item && hasText(item['imageUrl']) && !hasText(item['alt']) && !hasText(item['caption'])) {
            add('image.altMissing', 'warning', 'alt', `La imagen ${index + 1} de la galería no tiene texto alternativo (leyenda).`, section.id);
          }
        });
      }
    }
  }

  return warnings;
}

export function hasBlockingErrors(warnings: SeoWarning[], pageId: string): boolean {
  return warnings.some(w => w.pageId === pageId && w.severity === 'error');
}

function hasText(value: unknown): boolean {
  return typeof value === 'string' && value.trim().length > 0;
}
