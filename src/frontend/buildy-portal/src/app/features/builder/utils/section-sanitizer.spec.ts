import { SectionDto } from '../../../core/models';
import { makeSection } from '../testing/fake-builder-data-source';
import { sanitizeImageUrl, sanitizeSections, sanitizeStyles } from './section-sanitizer';

describe('section-sanitizer (Tarea 9 / 15-B)', () => {
  it('strips HTML from text, unsafe links and invalid colors', () => {
    const [hero] = sanitizeSections(
      [
        makeSection('a', 'hero', {
          headline: '<script>alert(1)</script>Hola <b>mundo</b>',
          ctaHref: 'javascript:alert(1)',
          secondaryCtaHref: 'https://ok.example/path',
          accentColor: 'expression(alert(1))'
        })
      ],
      'p1'
    );

    expect(hero.props['headline']).toBe('Hola mundo');
    expect(hero.props['ctaHref']).toBe('');
    expect(hero.props['secondaryCtaHref']).toBe('https://ok.example/path');
    expect(hero.props['accentColor']).toBeUndefined();
    expect(hero.pageId).toBe('p1');
  });

  it('drops unknown section types and renumbers order', () => {
    const sections = [
      makeSection('a', 'text', { title: 'A' }),
      { ...makeSection('x', 'text'), type: 'iframe' } as unknown as SectionDto,
      makeSection('b', 'footer', { brand: 'B' })
    ];

    const clean = sanitizeSections(sections, 'p1');

    expect(clean.map(s => s.id)).toEqual(['a', 'b']);
    expect(clean.map(s => s.order)).toEqual([0, 1]);
  });

  it('sanitizes list items and caps them to the schema maximum', () => {
    const items = Array.from({ length: 30 }, (_, i) => ({ imageUrl: i === 0 ? 'data:text/html,<x>' : `https://img/${i}.png`, caption: `<i>${i}</i>` }));
    const [gallery] = sanitizeSections([makeSection('g', 'gallery', { items })], 'p1');
    const clean = gallery.props['items'] as Record<string, string>[];

    expect(clean.length).toBe(24);
    expect(clean[0]).toEqual({ imageUrl: '', caption: '0' });
    expect(clean[1]).toEqual({ imageUrl: 'https://img/1.png', caption: '1' });
  });

  it('keeps only safe style values', () => {
    expect(
      sanitizeStyles({
        backgroundColor: '#ABCDEF',
        padding: '3rem 2rem',
        margin: '1rem; position: fixed',
        backgroundImage: 'javascript:alert(1)',
        boxShadow: 'url(evil)',
        opacity: 0.8
      })
    ).toEqual({ backgroundColor: '#abcdef', padding: '3rem 2rem', opacity: 0.8 });
  });

  it('accepts only https or relative image URLs', () => {
    expect(sanitizeImageUrl('https://cdn/x.png')).toBe('https://cdn/x.png');
    expect(sanitizeImageUrl('/media/x.png')).toBe('/media/x.png');
    expect(sanitizeImageUrl('mailto:a@b.c')).toBe('');
    expect(sanitizeImageUrl('//evil.com/x.png')).toBe('');
  });

  it('preserves non-edited template props as plain data', () => {
    const [about] = sanitizeSections([makeSection('a', 'about', { title: 'T', extra: { note: '<b>hi</b>' } })], 'p1');
    expect(about.props['extra']).toEqual({ note: 'hi' });
  });
});
