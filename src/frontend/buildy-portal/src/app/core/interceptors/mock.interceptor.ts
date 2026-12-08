/**
 * Mock Interceptor - Simulates Section 3.10 & 3.11 API endpoints when environment.useMocks is true
 */

import { HttpEvent, HttpHandlerFn, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { MockService } from '../http/mock.service';
import {
  AiSiteDraftRequest,
  ChangePlanRequest,
  CloneWebsiteRequest,
  ConnectDomainRequest,
  CreateLeadRequest,
  CreatePageRequest,
  CreateSiteFromAiProposalRequest,
  CreateWebsiteRequest,
  LoginRequest,
  RegisterRequest,
  ResetPasswordRequest,
  SectionDto,
  UpdatePageRequest,
  UpdateProfileRequest,
  UpdateWebsiteRequest,
  UpdateWhatsAppConfigRequest
} from '../models';

export const mockInterceptor: HttpInterceptorFn = (
  req: HttpRequest<unknown>,
  next: HttpHandlerFn
): Observable<HttpEvent<unknown>> => {
  if (!environment.useMocks) {
    return next(req);
  }

  const mock = inject(MockService);
  const path = extractPath(req.url);
  const method = req.method.toUpperCase();

  // Auth & Profile (/api/auth/*, /api/users/me)
  if (path === '/auth/register' && method === 'POST') {
    return mock.register(req.body as RegisterRequest);
  }
  if (path === '/auth/login' && method === 'POST') {
    return mock.login(req.body as LoginRequest);
  }
  if (path === '/auth/refresh' && method === 'POST') {
    return mock.refreshToken();
  }
  if (path === '/auth/logout' && method === 'POST') {
    return mock.logout();
  }
  if (path === '/auth/forgot-password' && method === 'POST') {
    const body = (req.body ?? {}) as { email?: string };
    return mock.forgotPassword(body.email ?? '');
  }
  if (path === '/auth/reset-password' && method === 'POST') {
    return mock.resetPassword(req.body as ResetPasswordRequest);
  }
  if (path === '/users/me' && method === 'GET') {
    return mock.getMe();
  }
  if (path === '/users/me' && method === 'PUT') {
    return mock.updateMe(req.body as UpdateProfileRequest);
  }

  // Billing (/api/billing/*)
  if (path === '/billing/plans' && method === 'GET') {
    return mock.getPlans();
  }
  if (path === '/billing/subscription' && method === 'GET') {
    return mock.getSubscription();
  }
  if (path === '/billing/subscription/change' && method === 'POST') {
    return mock.changePlan(req.body as ChangePlanRequest);
  }
  if (path === '/billing/invoices' && method === 'GET') {
    return mock.getInvoices();
  }

  // Dashboard & Templates
  if (path === '/sites/dashboard/stats' && method === 'GET') {
    return mock.getDashboardStats();
  }
  if (path === '/sites/templates' && method === 'GET') {
    return mock.getTemplates();
  }

  // Laby AI (/api/ai/* & /api/sites/from-ai-proposal)
  if (path === '/ai/site-drafts' && method === 'POST') {
    return mock.generateAiSiteDraft(req.body as AiSiteDraftRequest);
  }
  if (path === '/ai/usage' && method === 'GET') {
    return mock.getAiUsage();
  }
  if (path === '/sites/from-ai-proposal' && method === 'POST') {
    return mock.createFromAiProposal(req.body as CreateSiteFromAiProposalRequest);
  }

  // Sites - Slug availability
  if (path === '/sites/websites/check-slug' && method === 'GET') {
    const slug = req.params.get('slug') ?? '';
    const excludeId = req.params.get('excludeId') ?? undefined;
    return mock.checkSlugAvailability(slug, excludeId);
  }

  // Sites - Websites collection & item actions
  if (path === '/sites/websites' && method === 'GET') {
    return mock.getWebsites();
  }
  if (path === '/sites/websites' && method === 'POST') {
    return mock.createWebsite(req.body as CreateWebsiteRequest);
  }

  const websiteActionMatch = path.match(/^\/sites\/websites\/([^/]+)\/(publish|unpublish|clone|domains\/connect|domains\/verify|whatsapp|pages)$/);
  if (websiteActionMatch) {
    const [, siteId, action] = websiteActionMatch;
    if (action === 'publish' && method === 'POST') return mock.publishWebsite(siteId);
    if (action === 'unpublish' && method === 'POST') return mock.unpublishWebsite(siteId);
    if (action === 'clone' && method === 'POST') return mock.cloneWebsite(siteId, req.body as CloneWebsiteRequest);
    if (action === 'domains/connect' && method === 'POST') return mock.connectDomain(siteId, req.body as ConnectDomainRequest);
    if (action === 'domains/verify' && method === 'POST') return mock.verifyDomain(siteId);
    if (action === 'whatsapp' && method === 'GET') return mock.getWhatsAppConfig(siteId);
    if (action === 'whatsapp' && method === 'PUT') return mock.updateWhatsAppConfig(siteId, req.body as UpdateWhatsAppConfigRequest);
    if (action === 'pages' && method === 'GET') return mock.getPages(siteId);
    if (action === 'pages' && method === 'POST') return mock.createPage(siteId, req.body as CreatePageRequest);
  }

  const canvasUsageMatch = path.match(/^\/sites\/websites\/([^/]+)\/canvas-objects\/usage$/);
  if (canvasUsageMatch && method === 'GET') {
    return mock.getCanvasObjectUsage(canvasUsageMatch[1]);
  }

  const websiteItemMatch = path.match(/^\/sites\/websites\/([^/]+)$/);
  if (websiteItemMatch) {
    const siteId = websiteItemMatch[1];
    if (method === 'GET') return mock.getWebsite(siteId);
    if (method === 'PUT') return mock.updateWebsite(siteId, req.body as UpdateWebsiteRequest);
    if (method === 'DELETE') return mock.deleteWebsite(siteId);
  }

  // Sites - Pages & Sections
  const pageSectionsMatch = path.match(/^\/sites\/pages\/([^/]+)\/sections$/);
  if (pageSectionsMatch && method === 'PUT') {
    return mock.savePageSections(pageSectionsMatch[1], req.body as SectionDto[]);
  }

  const pageItemMatch = path.match(/^\/sites\/pages\/([^/]+)$/);
  if (pageItemMatch) {
    const pageId = pageItemMatch[1];
    if (method === 'GET') return mock.getPage(pageId);
    if (method === 'PUT') return mock.updatePage(pageId, req.body as UpdatePageRequest);
  }

  // Sites - Media
  if (path === '/sites/media' && method === 'GET') {
    return mock.getMedia(req.params.get('websiteId') ?? undefined);
  }
  if (path === '/sites/media' && method === 'POST') {
    const formData = req.body as FormData;
    const file = formData.get('file') as File;
    const websiteId = (formData.get('websiteId') as string | null) ?? undefined;
    const alt = (formData.get('alt') as string | null) ?? undefined;
    return mock.uploadMedia(file, websiteId, alt);
  }
  const mediaItemMatch = path.match(/^\/sites\/media\/([^/]+)$/);
  if (mediaItemMatch && method === 'DELETE') {
    return mock.deleteMedia(mediaItemMatch[1]);
  }

  // Sites - Forms & Leads
  if (path === '/sites/forms' && method === 'GET') {
    return mock.getForms(req.params.get('websiteId') ?? undefined);
  }
  if (path === '/sites/leads' && method === 'GET') {
    return mock.getLeads(req.params.get('websiteId') ?? undefined);
  }
  if (path === '/sites/public/leads' && method === 'POST') {
    return mock.submitPublicLead(req.body as CreateLeadRequest);
  }

  return next(req);
};

function extractPath(url: string): string {
  const withoutOrigin = url.replace(/^https?:\/\/[^/]+/, '');
  const withoutQuery = withoutOrigin.split('?')[0];
  return withoutQuery.startsWith('/api') ? withoutQuery.slice(4) : withoutQuery;
}
