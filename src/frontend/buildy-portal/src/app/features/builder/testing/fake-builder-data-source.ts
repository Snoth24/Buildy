/**
 * In-memory BuilderDataSource for unit tests of the builder.
 * Simulates server versions (page.updatedAt) so autosave and conflicts can be tested.
 */

import { HttpErrorResponse } from '@angular/common/http';
import { Observable, of, throwError } from 'rxjs';
import { CanvasObjectUsageDto, CreatePageRequest, MediaFileDto, PageDto, SectionDto, WebsiteDto } from '../../../core/models';
import { countSectionObjects, countSiteObjects } from '../canvas-editor/canvas-model';
import { BuilderDataSource } from '../data/builder-data-source';

let clock = 0;
export function nextVersion(): string {
  clock += 1;
  return new Date(Date.UTC(2026, 0, 1, 0, 0, clock)).toISOString();
}

export function makeSection(id: string, type: SectionDto['type'], props: Record<string, unknown> = {}): SectionDto {
  return {
    id,
    pageId: 'page-home',
    type,
    order: 0,
    name: type,
    props,
    styles: { padding: '3rem 2rem', backgroundColor: '#ffffff' },
    components: [],
    isVisible: true,
    createdAt: '2026-01-01T00:00:00.000Z',
    updatedAt: '2026-01-01T00:00:00.000Z'
  };
}

export function makePage(id: string, sections: SectionDto[], isHome = false): PageDto {
  return {
    id,
    websiteId: 'site-1',
    title: isHome ? 'Inicio' : id,
    slug: isHome ? '' : id,
    order: isHome ? 0 : 1,
    isHome,
    isPublished: false,
    seo: { title: '', description: '', keywords: [], customMetaTags: [] },
    sections: sections.map((s, order) => ({ ...s, pageId: id, order })),
    createdAt: '2026-01-01T00:00:00.000Z',
    updatedAt: nextVersion()
  };
}

export class FakeBuilderDataSource extends BuilderDataSource {
  website = { id: 'site-1', name: 'Mi Veterinaria', slug: 'mi-veterinaria', publishedUrl: 'https://mi-veterinaria.buildy.local' } as WebsiteDto;
  pages: PageDto[];
  media: MediaFileDto[] = [];
  saveCalls: { pageId: string; sections: SectionDto[] }[] = [];
  failSaves = false;
  respondConflict = false;
  published = 0;
  /** ObjectsPerWebsite of the simulated plan (null: not limited). Saves that add objects over it get 403. */
  objectLimit: number | null = 400;
  planName = 'Free';
  usageCalls = 0;

  constructor(pages?: PageDto[]) {
    super();
    this.pages = pages ?? [
      makePage(
        'page-home',
        [
          makeSection('s-hero', 'hero', { headline: 'Hola', ctaText: 'Contactar', ctaHref: '#contacto' }),
          makeSection('s-services', 'services', { title: 'Servicios', items: ['Consulta', 'Vacunas'] }),
          makeSection('s-footer', 'footer', { brand: 'Mi Veterinaria' })
        ],
        true
      ),
      makePage('page-about', [makeSection('s-text', 'text', { title: 'Nosotros', body: 'Texto' })])
    ];
  }

  /** Simulates another session saving the page. */
  touchOnServer(pageId: string): void {
    this.pages = this.pages.map(p => (p.id === pageId ? { ...p, updatedAt: nextVersion() } : p));
  }

  getWebsite(): Observable<WebsiteDto> {
    return of(structuredClone(this.website));
  }

  getPages(): Observable<PageDto[]> {
    return of(structuredClone(this.pages));
  }

  getPage(pageId: string): Observable<PageDto> {
    const page = this.pages.find(p => p.id === pageId);
    return page ? of(structuredClone(page)) : throwError(() => new HttpErrorResponse({ status: 404 }));
  }

  createPage(_siteId: string, req: CreatePageRequest): Observable<PageDto> {
    const page = { ...makePage(`page-${req.slug}`, []), title: req.title, slug: req.slug };
    this.pages = [...this.pages, page];
    return of(structuredClone(page));
  }

  saveSections(pageId: string, sections: SectionDto[]): Observable<PageDto> {
    if (this.failSaves) return throwError(() => new HttpErrorResponse({ status: 500, error: { detail: 'Fallo simulado.' } }));
    if (this.respondConflict) return throwError(() => new HttpErrorResponse({ status: 409 }));
    const current = countSiteObjects(this.pages);
    const before = countSectionObjects(this.pages.find(p => p.id === pageId)?.sections ?? []);
    const added = countSectionObjects(sections) - before;
    if (this.objectLimit !== null && added > 0 && current + added > this.objectLimit) {
      return throwError(
        () =>
          new HttpErrorResponse({
            status: 403,
            error: { title: 'Sites.PlanLimitExceeded', detail: `The ${this.planName} plan allows ${this.objectLimit} objects per website.` }
          })
      );
    }
    this.saveCalls.push({ pageId, sections: structuredClone(sections) });
    const updatedAt = nextVersion();
    this.pages = this.pages.map(p => (p.id === pageId ? { ...p, sections: structuredClone(sections), updatedAt } : p));
    return of(structuredClone(this.pages.find(p => p.id === pageId)!));
  }

  getMedia(): Observable<MediaFileDto[]> {
    return of(this.media);
  }

  uploadMedia(file: File): Observable<MediaFileDto> {
    const media = { id: `m-${this.media.length}`, url: `https://cdn.buildy.local/${file.name}`, originalName: file.name } as MediaFileDto;
    this.media = [media, ...this.media];
    return of(media);
  }

  publish(): Observable<WebsiteDto> {
    this.published += 1;
    return of({ ...this.website, status: 'published' } as WebsiteDto);
  }

  getCanvasUsage(siteId: string): Observable<CanvasObjectUsageDto> {
    this.usageCalls += 1;
    const current = countSiteObjects(this.pages);
    return of({
      websiteId: siteId,
      current,
      limit: this.objectLimit,
      planName: this.planName,
      canAdd: this.objectLimit === null || current < this.objectLimit
    });
  }
}
