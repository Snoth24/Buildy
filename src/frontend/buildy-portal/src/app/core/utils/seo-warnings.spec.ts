import { PageDto, SectionDto } from '../models';
import { analyzeSeo, draftFromPage, hasBlockingErrors, isValidOgImageUrl, keywordsToList, normalizeSlug } from './seo-warnings';

function section(type: string, props: Record<string, unknown>, isVisible = true): SectionDto {
  return {
    id: `s-${type}-${Math.random()}`,
    pageId: 'p',
    type: type as SectionDto['type'],
    order: 0,
    props,
    styles: {},
    components: [],
    isVisible,
    createdAt: '',
    updatedAt: ''
  };
}

function page(id: string, overrides: Partial<PageDto> = {}): PageDto {
  return {
    id,
    websiteId: 'w1',
    title: `Página ${id}`,
    slug: id,
    order: 0,
    isHome: false,
    isPublished: false,
    seo: {
      title: `Título SEO de la página ${id}`,
      description: 'Una meta descripción con suficientes caracteres para los buscadores.',
      keywords: [],
      customMetaTags: []
    },
    sections: [],
    createdAt: '',
    updatedAt: '',
    ...overrides
  };
}

const codes = (warnings: ReturnType<typeof analyzeSeo>, pageId: string) =>
  warnings.filter(w => w.pageId === pageId).map(w => w.code);

describe('analyzeSeo', () => {
  it('gives no warnings for a well-described page', () => {
    expect(analyzeSeo([page('servicios')])).toEqual([]);
  });

  it('flags missing, long and duplicate titles and descriptions', () => {
    const home = page('home', {
      isHome: true,
      slug: '',
      seo: { title: 't'.repeat(70), description: '', keywords: [], noIndex: true, customMetaTags: [] }
    });
    const a = page('a', { seo: { title: 'Mismo', description: 'Corta', keywords: [], customMetaTags: [] } });
    const b = page('b', { seo: { title: 'mismo', description: 'x'.repeat(200), keywords: [], customMetaTags: [] } });

    const warnings = analyzeSeo([home, a, b]);

    expect(codes(warnings, 'home')).toEqual(expect.arrayContaining(['title.tooLong', 'description.missing', 'home.noIndex']));
    expect(codes(warnings, 'a')).toEqual(expect.arrayContaining(['title.duplicate', 'description.tooShort', 'title.tooShort']));
    expect(codes(warnings, 'b')).toEqual(expect.arrayContaining(['title.duplicate', 'description.tooLong']));
  });

  it('flags missing alt texts of visible images, accepting gallery captions', () => {
    const p = page('galeria', {
      sections: [
        section('image', { imageUrl: 'https://cdn.example/a.png', alt: '' }),
        section('gallery', { items: [{ imageUrl: 'https://cdn.example/1.png', caption: 'Consultorio' }, { imageUrl: 'https://cdn.example/2.png' }] }),
        section('image', { imageUrl: 'https://cdn.example/oculta.png' }, false)
      ]
    });

    const alt = analyzeSeo([p]).filter(w => w.code === 'image.altMissing');

    expect(alt.length).toBe(2);
    expect(alt[1].message).toContain('imagen 2');
  });

  it('uses unsaved drafts: duplicate, reserved and invalid URLs block saving', () => {
    const a = page('a');
    const b = page('b');
    const draftB = { ...draftFromPage(b), slug: 'A' };

    let warnings = analyzeSeo([a, b], { b: draftB });
    expect(codes(warnings, 'b')).toContain('slug.duplicate');
    expect(hasBlockingErrors(warnings, 'b')).toBe(true);

    warnings = analyzeSeo([a, b], { b: { ...draftB, slug: 'api' } });
    expect(codes(warnings, 'b')).toContain('slug.invalid');

    warnings = analyzeSeo([a, b], { b: { ...draftB, slug: 'nueva-url', ogImageUrl: 'javascript:alert(1)' } });
    expect(codes(warnings, 'b')).toEqual(['ogImage.invalid']);
    expect(hasBlockingErrors(warnings, 'a')).toBe(false);
  });
});

describe('seo helpers', () => {
  it('normalizes slugs like the API', () => {
    expect(normalizeSlug('  Nuestros Servicios ')).toBe('nuestros-servicios');
    expect(normalizeSlug('Peluquería & Baño')).toBe('peluqueria-bano');
  });

  it('splits keywords without duplicates', () => {
    expect(keywordsToList('veterinaria, Vacunas, , vacunas')).toEqual(['veterinaria', 'Vacunas']);
  });

  it('accepts only https or site paths as social images', () => {
    expect(isValidOgImageUrl('')).toBe(true);
    expect(isValidOgImageUrl('/media/og.png')).toBe(true);
    expect(isValidOgImageUrl('https://cdn.example/og.png')).toBe(true);
    expect(isValidOgImageUrl('http://cdn.example/og.png')).toBe(false);
    expect(isValidOgImageUrl('//evil.example/x.png')).toBe(false);
    expect(isValidOgImageUrl('javascript:alert(1)')).toBe(false);
  });
});
