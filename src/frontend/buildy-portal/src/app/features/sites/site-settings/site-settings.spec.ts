import { analyzeSeo } from '../../../core/utils/seo-warnings';
import { PageDto } from '../../../core/models';

describe('site settings SEO warnings', () => {
  it('flags missing title/description, noIndex on home, and missing image alt', () => {
    const pages: PageDto[] = [
      {
        id: 'p1',
        websiteId: 'w1',
        title: 'Inicio',
        slug: '',
        order: 0,
        isHome: true,
        isPublished: false,
        seo: {
          title: '',
          description: 'corta',
          keywords: [],
          noIndex: true,
          customMetaTags: []
        },
        sections: [
          {
            id: 's1',
            pageId: 'p1',
            type: 'image',
            order: 0,
            props: { imageUrl: 'https://placehold.co/600x400', alt: '' },
            styles: {},
            components: [],
            isVisible: true,
            createdAt: '',
            updatedAt: ''
          }
        ],
        createdAt: '',
        updatedAt: ''
      }
    ];

    const codes = analyzeSeo(pages).map(w => w.code);
    expect(codes).toEqual(expect.arrayContaining(['title.missing', 'description.tooShort', 'home.noIndex', 'image.altMissing']));
  });
});
