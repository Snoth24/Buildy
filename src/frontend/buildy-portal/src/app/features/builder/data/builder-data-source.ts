/**
 * Data access used by the builder.
 *
 * The builder depends on this small abstraction instead of the whole API facade, so
 * tests (and, if ever needed, an isolated simulated API) can replace it with a single
 * provider. The default implementation calls the Sites endpoints documented in
 * docs/sites/api.md through BuildyApiService; with environment.useMocks = true those
 * requests are answered by the portal mock interceptor.
 */

import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { CanvasObjectUsageDto, CreatePageRequest, MediaFileDto, PageDto, SectionDto, WebsiteDto } from '../../../core/models';
import { BuildyApiService } from '../../../core/services/buildy-api.service';

export abstract class BuilderDataSource {
  abstract getWebsite(siteId: string): Observable<WebsiteDto>;
  abstract getPages(siteId: string): Observable<PageDto[]>;
  abstract getPage(pageId: string): Observable<PageDto>;
  abstract createPage(siteId: string, req: CreatePageRequest): Observable<PageDto>;
  abstract saveSections(pageId: string, sections: SectionDto[]): Observable<PageDto>;
  abstract getMedia(siteId: string): Observable<MediaFileDto[]>;
  abstract uploadMedia(file: File, siteId: string): Observable<MediaFileDto>;
  abstract publish(siteId: string): Observable<WebsiteDto>;
  /** Canvas objects of the site and the plan limit (ObjectsPerWebsite). */
  abstract getCanvasUsage(siteId: string): Observable<CanvasObjectUsageDto>;
}

@Injectable()
export class HttpBuilderDataSource extends BuilderDataSource {
  private readonly api = inject(BuildyApiService);

  getWebsite(siteId: string): Observable<WebsiteDto> {
    return this.api.getWebsite(siteId);
  }

  getPages(siteId: string): Observable<PageDto[]> {
    return this.api.getPages(siteId).pipe(map(res => [...res.items].sort((a, b) => a.order - b.order)));
  }

  getPage(pageId: string): Observable<PageDto> {
    return this.api.getPage(pageId);
  }

  createPage(siteId: string, req: CreatePageRequest): Observable<PageDto> {
    return this.api.createPage(siteId, req);
  }

  saveSections(pageId: string, sections: SectionDto[]): Observable<PageDto> {
    return this.api.savePageSections(pageId, sections);
  }

  getMedia(siteId: string): Observable<MediaFileDto[]> {
    return this.api.getMedia(siteId).pipe(map(res => res.items));
  }

  uploadMedia(file: File, siteId: string): Observable<MediaFileDto> {
    return this.api.uploadMedia(file, siteId);
  }

  publish(siteId: string): Observable<WebsiteDto> {
    return this.api.publishWebsite(siteId);
  }

  getCanvasUsage(siteId: string): Observable<CanvasObjectUsageDto> {
    return this.api.getCanvasObjectUsage(siteId);
  }
}
