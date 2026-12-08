import { describe, expect, it } from 'vitest';
import { mapAiSectionProps } from './ai-proposal-props';

describe('mapAiSectionProps', () => {
  it('maps a hero to headline, subheadline and CTA using the palette color', () => {
    const props = mapAiSectionProps(
      { type: 'hero', title: 'Bienvenido', body: 'Cuidamos a tu mascota', props: { buttonText: 'Conócenos', href: '#servicios' } },
      'Patitas',
      { primary: '#0F766E' }
    );

    expect(props).toEqual({
      headline: 'Bienvenido',
      subheadline: 'Cuidamos a tu mascota',
      ctaText: 'Conócenos',
      ctaHref: '#servicios',
      accentColor: '#0F766E'
    });
  });

  it('turns pipe-separated services into builder items', () => {
    const props = mapAiSectionProps(
      { type: 'services', title: 'Servicios', body: 'Consultas; Vacunas', props: { items: 'Consultas| Vacunas |' } },
      'Patitas'
    );

    expect(props['items']).toEqual([
      { title: 'Consultas', description: '' },
      { title: 'Vacunas', description: '' }
    ]);
    expect(props['subtitle']).toBe('');
  });

  it('uses the site name as footer brand and keeps the CTA link', () => {
    expect(mapAiSectionProps({ type: 'footer', body: '© Patitas' }, 'Patitas Felices')).toEqual({
      brand: 'Patitas Felices',
      copyright: '© Patitas'
    });
    expect(
      mapAiSectionProps({ type: 'cta', title: 'Hablemos', body: 'Escríbenos', props: { buttonText: 'Contactar', href: '/contacto' } }, 'X')
    ).toEqual({ title: 'Hablemos', body: 'Escríbenos', buttonText: 'Contactar', buttonHref: '/contacto' });
  });
});
