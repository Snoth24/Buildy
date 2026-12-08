/**
 * Typed Domain API Facade Services (Billing, Sites, Pages, Media, Leads, WhatsApp, Domains, Laby AI)
 *
 * With environment.useMocks = false, responses of the real API are adapted to the portal models
 * (core/http/api-mappers.ts). With mocks they already have the portal shape and pass through.
 */

import { Injectable } from '@angular/core';
import { HttpParams } from '@angular/common/http';
import { Observable, forkJoin, map, of, switchMap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ApiClient } from '../http/api-client';
import {
  ApiChangeResult,
  ApiDashboardStats,
  ApiPage,
  ApiPaginated,
  ApiPlan,
  ApiSubscription,
  ApiTemplate,
  ApiWebsite,
  mapDashboardStats,
  mapPage,
  mapPaginated,
  mapPlan,
  mapSubscription,
  mapTemplate,
  mapWebsite,
  toPaginated
} from '../http/api-mappers';
import {
  AiSiteDraftProposal,
  AiSiteDraftRequest,
  AiUsageDto,
  CanvasObjectUsageDto,
  ChangePlanRequest,
  CloneWebsiteRequest,
  ConnectDomainRequest,
  CreateLeadRequest,
  CreatePageRequest,
  CreateSiteFromAiProposalRequest,
  CreateWebsiteRequest,
  DashboardStatsDto,
  DomainVerificationResultDto,
  FormDto,
  InvoiceDto,
  LeadDto,
  MediaFileDto,
  PageDto,
  PaginatedResponse,
  PlanDto,
  SectionDto,
  SubscriptionDto,
  TemplateDto,
  UpdatePageRequest,
  UpdateWebsiteRequest,
  UpdateWhatsAppConfigRequest,
  WebsiteDto,
  WhatsAppConfigDto
} from '../models';

/** List endpoints of the API require paging; the portal lists show one page of up to 100. */
const LIST_PAGE_SIZE = 100;

@Injectable({ providedIn: 'root' })
export class BuildyApiService extends ApiClient {
  /** True when talking to the real API (responses need adapting). */
  protected readonly realApi = !environment.useMocks;

  /** Calls the endpoint and adapts the real API response; mocks pass through untouched. */
  private adapted<A, P>(request: Observable<unknown>, adapt: (raw: A) => P): Observable<P> {
    return this.realApi ? request.pipe(map(raw => adapt(raw as A))) : (request as Observable<P>);
  }

  private pageParams(params = new HttpParams()): HttpParams {
    return this.realApi ? params.set('page', 1).set('pageSize', LIST_PAGE_SIZE) : params;
  }

  // Billing
  getPlans(): Observable<PlanDto[]> {
    return this.adapted<ApiPlan[], PlanDto[]>(this.get('/billing/plans'), plans => plans.map(mapPlan));
  }

  getSubscription(): Observable<SubscriptionDto> {
    if (!this.realApi) {
      return this.get<SubscriptionDto>('/billing/subscription');
    }
    return forkJoin([this.get<ApiSubscription>('/billing/subscription'), this.getPlans()]).pipe(
      map(([sub, plans]) => mapSubscription(sub, plans))
    );
  }

  /**
   * The API changes plans by code. A paid plan answers 202 with a pending manual payment: the
   * returned subscription keeps the current plan until the payment is verified.
   */
  changePlan(req: ChangePlanRequest): Observable<SubscriptionDto> {
    if (!this.realApi) {
      return this.post<SubscriptionDto>('/billing/subscription/change', req);
    }
    return this.post<ApiChangeResult>('/billing/subscription/change', { planCode: req.planId }).pipe(
      switchMap(result => this.getPlans().pipe(map(plans => mapSubscription(result.subscription, plans))))
    );
  }

  /** The API has no invoices yet (manual payments only): the real API returns an empty history. */
  getInvoices(): Observable<PaginatedResponse<InvoiceDto>> {
    return this.realApi
      ? of(toPaginated<InvoiceDto>([]))
      : this.get<PaginatedResponse<InvoiceDto>>('/billing/invoices');
  }

  // Dashboard & Templates
  getDashboardStats(): Observable<DashboardStatsDto> {
    if (!this.realApi) {
      return this.get<DashboardStatsDto>('/sites/dashboard/stats');
    }
    return forkJoin([this.get<ApiDashboardStats>('/sites/dashboard/stats'), this.getSubscription()]).pipe(
      map(([stats, subscription]) => mapDashboardStats(stats, subscription))
    );
  }

  getTemplates(): Observable<PaginatedResponse<TemplateDto>> {
    return this.adapted<ApiTemplate[], PaginatedResponse<TemplateDto>>(
      this.get('/sites/templates'),
      templates => toPaginated(templates.map(mapTemplate))
    );
  }

  // Websites
  getWebsites(): Observable<PaginatedResponse<WebsiteDto>> {
    return this.adapted<ApiPaginated<ApiWebsite>, PaginatedResponse<WebsiteDto>>(
      this.get('/sites/websites', this.pageParams()),
      res => mapPaginated(res, mapWebsite)
    );
  }

  getWebsite(id: string): Observable<WebsiteDto> {
    return this.adapted(this.get(`/sites/websites/${id}`), mapWebsite);
  }

  /** Canvas objects (Stencils) saved in the website and the plan limit (ObjectsPerWebsite). */
  getCanvasObjectUsage(websiteId: string): Observable<CanvasObjectUsageDto> {
    return this.get<CanvasObjectUsageDto>(`/sites/websites/${websiteId}/canvas-objects/usage`);
  }

  checkSlugAvailability(slug: string, excludeId?: string): Observable<{ available: boolean; slug: string }> {
    let params = new HttpParams().set('slug', slug);
    if (excludeId) {
      params = params.set('excludeId', excludeId);
    }
    return this.get<{ available: boolean; slug: string }>('/sites/websites/check-slug', params);
  }

  createWebsite(req: CreateWebsiteRequest): Observable<WebsiteDto> {
    return this.adapted(this.post('/sites/websites', req), mapWebsite);
  }

  createFromAiProposal(req: CreateSiteFromAiProposalRequest): Observable<WebsiteDto> {
    return this.adapted(this.post('/sites/from-ai-proposal', req), mapWebsite);
  }

  updateWebsite(id: string, req: UpdateWebsiteRequest): Observable<WebsiteDto> {
    return this.adapted(this.put(`/sites/websites/${id}`, req), mapWebsite);
  }

  cloneWebsite(id: string, req: CloneWebsiteRequest): Observable<WebsiteDto> {
    return this.adapted(this.post(`/sites/websites/${id}/clone`, req), mapWebsite);
  }

  deleteWebsite(id: string): Observable<void> {
    return this.delete<void>(`/sites/websites/${id}`);
  }

  publishWebsite(id: string): Observable<WebsiteDto> {
    return this.adapted(this.post(`/sites/websites/${id}/publish`, {}), mapWebsite);
  }

  unpublishWebsite(id: string): Observable<WebsiteDto> {
    return this.adapted(this.post(`/sites/websites/${id}/unpublish`, {}), mapWebsite);
  }

  connectDomain(id: string, req: ConnectDomainRequest): Observable<DomainVerificationResultDto> {
    return this.post<DomainVerificationResultDto>(`/sites/websites/${id}/domains/connect`, req);
  }

  verifyDomain(id: string): Observable<DomainVerificationResultDto> {
    return this.post<DomainVerificationResultDto>(`/sites/websites/${id}/domains/verify`, {});
  }

  // Pages & Sections
  getPages(websiteId: string): Observable<PaginatedResponse<PageDto>> {
    return this.adapted<ApiPage[], PaginatedResponse<PageDto>>(
      this.get(`/sites/websites/${websiteId}/pages`),
      pages => toPaginated(pages.map(mapPage))
    );
  }

  getPage(pageId: string): Observable<PageDto> {
    return this.adapted(this.get(`/sites/pages/${pageId}`), mapPage);
  }

  createPage(websiteId: string, req: CreatePageRequest): Observable<PageDto> {
    return this.adapted(this.post(`/sites/websites/${websiteId}/pages`, req), mapPage);
  }

  updatePage(pageId: string, req: UpdatePageRequest): Observable<PageDto> {
    return this.adapted(this.put(`/sites/pages/${pageId}`, req), mapPage);
  }

  savePageSections(pageId: string, sections: SectionDto[]): Observable<PageDto> {
    return this.adapted(this.put(`/sites/pages/${pageId}/sections`, sections), mapPage);
  }

  // Media
  getMedia(websiteId?: string): Observable<PaginatedResponse<MediaFileDto>> {
    const params = websiteId ? new HttpParams().set('websiteId', websiteId) : undefined;
    return this.get<PaginatedResponse<MediaFileDto>>('/sites/media', this.pageParams(params));
  }

  uploadMedia(file: File, websiteId?: string, alt?: string): Observable<MediaFileDto> {
    const formData = new FormData();
    formData.append('file', file);
    if (websiteId) formData.append('websiteId', websiteId);
    if (alt) formData.append('alt', alt);
    return this.post<MediaFileDto>('/sites/media', formData);
  }

  deleteMedia(id: string): Observable<void> {
    return this.delete<void>(`/sites/media/${id}`);
  }

  // Forms, Leads, WhatsApp
  getForms(websiteId?: string): Observable<FormDto[]> {
    const params = websiteId ? new HttpParams().set('websiteId', websiteId) : undefined;
    return this.get<FormDto[]>('/sites/forms', params);
  }

  getLeads(websiteId?: string): Observable<PaginatedResponse<LeadDto>> {
    const params = websiteId ? new HttpParams().set('websiteId', websiteId) : undefined;
    return this.get<PaginatedResponse<LeadDto>>('/sites/leads', this.pageParams(params));
  }

  submitPublicLead(req: CreateLeadRequest): Observable<LeadDto> {
    return this.post<LeadDto>('/sites/public/leads', req);
  }

  getWhatsAppConfig(websiteId: string): Observable<WhatsAppConfigDto> {
    return this.get<WhatsAppConfigDto>(`/sites/websites/${websiteId}/whatsapp`);
  }

  updateWhatsAppConfig(websiteId: string, req: UpdateWhatsAppConfigRequest): Observable<WhatsAppConfigDto> {
    return this.put<WhatsAppConfigDto>(`/sites/websites/${websiteId}/whatsapp`, req);
  }

  // Laby AI
  generateAiSiteDraft(req: AiSiteDraftRequest): Observable<AiSiteDraftProposal> {
    return this.post<AiSiteDraftProposal>('/ai/site-drafts', req);
  }

  getAiUsage(): Observable<AiUsageDto> {
    return this.get<AiUsageDto>('/ai/usage');
  }
}
