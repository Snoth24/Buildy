/**
 * Stateful Mock API Service (ES Module, no CommonJS require)
 * Simulates backend behavior including multi-tenant plan limits, sites, pages,
 * templates, media uploads, form leads, WhatsApp config, domains, and Laby AI.
 */

import { Injectable } from '@angular/core';
import { HttpErrorResponse, HttpResponse } from '@angular/common/http';
import { Observable, of, throwError, delay } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  AiSiteDraftProposal,
  AiSiteDraftRequest,
  AiUsageDto,
  AuthenticationResponse,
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
  LoginRequest,
  MediaFileDto,
  PageDto,
  PlanDto,
  ProblemDetails,
  RegisterRequest,
  ResetPasswordRequest,
  SectionDto,
  SubscriptionDto,
  TemplateDto,
  TenantDto,
  UpdatePageRequest,
  UpdateProfileRequest,
  UpdateWebsiteRequest,
  UpdateWhatsAppConfigRequest,
  UserProfileResponse,
  WebsiteDto,
  WhatsAppConfigDto
} from '../models';
import { mockUserProfile, mockTenant } from './mock-data-core';
import { mockPlans } from './mock-data-plans';
import { mockSubscription, mockInvoices } from './mock-data-billing';
import { mockTemplates } from './mock-data-templates-data';
import { mockWebsites } from './mock-data-websites';
import { mockPages } from './mock-data-pages';
import { mockMediaFiles, mockLeads } from './mock-data-media-leads';
import { mockForms, mockWhatsAppConfig } from './mock-data-forms-wa';
import { mockAiSiteDraftProposal, mockAiUsage, mockDashboardStats } from './mock-data-dashboard-ai';
import { baseGlobalStyles } from './mock-data-templates';
import { sanitizePlainText, validateMediaFile } from '../utils/sanitizer.util';
import { mapAiSectionProps } from '../utils/ai-proposal-props';
import { CanvasObjectUsageDto, SectionDto as CanvasSectionDto } from '../models';

/** Canvas objects stored in a page's `canvas` sections (what ObjectsPerWebsite counts). */
function countSectionObjects(sections: readonly CanvasSectionDto[]): number {
  return sections.reduce((sum, s) => {
    const objects = s.type === 'canvas' ? (s.props as { objects?: unknown } | null)?.objects : undefined;
    return sum + (Array.isArray(objects) ? objects.length : 0);
  }, 0);
}

@Injectable({ providedIn: 'root' })
export class MockService {
  private readonly mockDelay = environment.mockDelay;

  private user: UserProfileResponse = structuredClone(mockUserProfile);
  private tenant: TenantDto = structuredClone(mockTenant);
  private plans: PlanDto[] = structuredClone(mockPlans);
  private subscription: SubscriptionDto = structuredClone(mockSubscription);
  private invoices: InvoiceDto[] = structuredClone(mockInvoices);
  private templates: TemplateDto[] = structuredClone(mockTemplates);
  private websites: WebsiteDto[] = structuredClone(mockWebsites);
  private pages: PageDto[] = structuredClone(mockPages);
  private mediaFiles: MediaFileDto[] = structuredClone(mockMediaFiles);
  private leads: LeadDto[] = structuredClone(mockLeads);
  private forms: FormDto[] = structuredClone(mockForms);
  private whatsappConfigs: WhatsAppConfigDto[] = [structuredClone(mockWhatsAppConfig)];
  private aiUsage: AiUsageDto = structuredClone(mockAiUsage);

  private ok<T>(body: T, status = 200): Observable<HttpResponse<T>> {
    return of(new HttpResponse({ status, body })).pipe(delay(this.mockDelay));
  }

  private problem(status: number, title: string, detail: string, errors?: Record<string, string[]>): Observable<never> {
    const problem: ProblemDetails = {
      type: `https://httpstatuses.com/${status}`,
      title,
      status,
      detail,
      errors
    };
    return throwError(
      () =>
        new HttpErrorResponse({
          status,
          statusText: title,
          error: problem
        })
    );
  }

  // ============================================================================
  // AUTH & PROFILE (aligned with IdentityEndpoints.cs)
  // ============================================================================

  register(req: RegisterRequest): Observable<HttpResponse<AuthenticationResponse>> {
    if (!req?.email || !req?.password || req.password.length < 12) {
      return this.problem(
        400,
        'Identity.Validation',
        'Verifica tu correo y usa una contraseña de al menos 12 caracteres.'
      );
    }
    const tenantId = `tenant-${Date.now()}`;
    this.tenant = {
      ...this.tenant,
      id: tenantId,
      name: sanitizePlainText(req.tenantName, 200),
      slug: this.slugify(req.tenantName)
    };
    this.user = {
      id: `user-${Date.now()}`,
      displayName: sanitizePlainText(req.displayName, 200),
      email: req.email,
      tenantId,
      role: 'Owner'
    };
    return this.ok<AuthenticationResponse>(
      {
        accessToken: 'mock-jwt-access-token',
        accessTokenExpiresAt: new Date(Date.now() + 15 * 60_000).toISOString(),
        user: this.user
      },
      201
    );
  }

  login(req: LoginRequest): Observable<HttpResponse<AuthenticationResponse>> {
    if (!req?.email || !req?.password) {
      return this.problem(400, 'Identity.InvalidCredentials', 'Ingresa tu correo y contraseña.');
    }
    this.user = {
      ...this.user,
      email: req.email,
      tenantId: req.tenantId || this.user.tenantId
    };
    return this.ok<AuthenticationResponse>({
      accessToken: 'mock-jwt-access-token',
      accessTokenExpiresAt: new Date(Date.now() + 15 * 60_000).toISOString(),
      user: this.user
    });
  }

  refreshToken(): Observable<HttpResponse<AuthenticationResponse>> {
    return this.ok<AuthenticationResponse>({
      accessToken: `mock-jwt-access-token-${Date.now()}`,
      accessTokenExpiresAt: new Date(Date.now() + 15 * 60_000).toISOString(),
      user: this.user
    });
  }

  logout(): Observable<HttpResponse<void>> {
    return this.ok(undefined, 204);
  }

  forgotPassword(_email: string): Observable<HttpResponse<void>> {
    return this.ok(undefined, 202);
  }

  resetPassword(req: ResetPasswordRequest): Observable<HttpResponse<void>> {
    if (!req?.token || !req?.newPassword || req.newPassword.length < 12) {
      return this.problem(400, 'Identity.InvalidToken', 'Token inválido o contraseña menor a 12 caracteres.');
    }
    return this.ok(undefined, 204);
  }

  getMe(): Observable<HttpResponse<UserProfileResponse>> {
    return this.ok(this.user);
  }

  updateMe(req: UpdateProfileRequest): Observable<HttpResponse<UserProfileResponse>> {
    this.user = {
      ...this.user,
      displayName: sanitizePlainText(req.displayName, 200)
    };
    return this.ok(this.user);
  }

  // ============================================================================
  // BILLING
  // ============================================================================

  getPlans(): Observable<HttpResponse<PlanDto[]>> {
    return this.ok(this.plans);
  }

  getSubscription(): Observable<HttpResponse<SubscriptionDto>> {
    return this.ok(this.subscription);
  }

  changePlan(req: ChangePlanRequest): Observable<HttpResponse<SubscriptionDto>> {
    const plan = this.plans.find(p => p.id === req.planId || p.name === req.planId);
    if (!plan) {
      return this.problem(404, 'Plan no encontrado', 'El plan seleccionado no existe.');
    }
    this.subscription = {
      ...this.subscription,
      planId: plan.id,
      plan,
      billingCycle: req.billingCycle ?? this.subscription.billingCycle,
      status: 'active',
      updatedAt: new Date().toISOString()
    };
    this.tenant = {
      ...this.tenant,
      plan: { id: plan.id, name: plan.name, displayName: plan.displayName }
    };
    return this.ok(this.subscription);
  }

  getInvoices(): Observable<HttpResponse<unknown>> {
    return this.ok({
      items: this.invoices,
      page: 1,
      pageSize: 10,
      totalItems: this.invoices.length,
      totalPages: 1
    });
  }

  // ============================================================================
  // TEMPLATES & DASHBOARD
  // ============================================================================

  getTemplates(): Observable<HttpResponse<unknown>> {
    return this.ok({
      items: this.templates,
      page: 1,
      pageSize: 20,
      totalItems: this.templates.length,
      totalPages: 1
    });
  }

  getDashboardStats(): Observable<HttpResponse<DashboardStatsDto>> {
    const limits = this.subscription.plan.limits;
    const usedStorageMb = Math.round(
      this.mediaFiles.reduce((acc, m) => acc + m.size, 0) / (1024 * 1024)
    );
    const publishedCount = this.websites.filter(w => w.status === 'published').length;
    const stats: DashboardStatsDto = {
      ...mockDashboardStats,
      websites: {
        total: this.websites.length,
        published: publishedCount,
        draft: this.websites.filter(w => w.status !== 'published').length,
        totalViews: this.websites.reduce((sum, w) => sum + w.stats.totalViews, 0),
        totalLeads: this.leads.length,
        conversionRate: 3.6
      },
      leads: {
        ...mockDashboardStats.leads,
        total: this.leads.length,
        new: this.leads.filter(l => l.status === 'new').length,
        thisMonth: this.leads.length
      },
      subscription: {
        planName: this.subscription.plan.name,
        planDisplayName: this.subscription.plan.displayName,
        status: this.subscription.status,
        currentPeriodEnd: this.subscription.currentPeriodEnd,
        limits,
        usage: {
          websites: {
            current: this.websites.length,
            limit: limits.websites,
            percentage: Math.min(100, Math.round((this.websites.length / Math.max(1, limits.websites)) * 100))
          },
          storage: {
            current: usedStorageMb,
            limit: limits.storageMb,
            percentage: Math.min(100, Math.round((usedStorageMb / Math.max(1, limits.storageMb)) * 100))
          },
          aiCredits: {
            current: this.aiUsage.current,
            limit: limits.aiCreditsPerMonth,
            percentage: Math.min(100, Math.round((this.aiUsage.current / Math.max(1, limits.aiCreditsPerMonth)) * 100))
          },
          leads: {
            current: this.leads.length,
            limit: limits.leadsPerMonth,
            percentage: Math.min(100, Math.round((this.leads.length / Math.max(1, limits.leadsPerMonth)) * 100))
          },
          teamMembers: {
            current: 1,
            limit: limits.teamMembers,
            percentage: Math.min(100, Math.round((1 / Math.max(1, limits.teamMembers)) * 100))
          }
        }
      },
      aiUsage: {
        creditsUsed: this.aiUsage.current,
        creditsLimit: limits.aiCreditsPerMonth,
        requestsCount: this.aiUsage.current,
        byFeature: { 'site-draft': this.aiUsage.current }
      },
      storage: {
        usedMb: usedStorageMb,
        limitMb: limits.storageMb,
        percentage: Math.min(100, Math.round((usedStorageMb / Math.max(1, limits.storageMb)) * 100)),
        byType: { images: usedStorageMb }
      }
    };
    return this.ok(stats);
  }

  // ============================================================================
  // WEBSITES (CRUD, DUPLICATE, PUBLISH, DOMAINS, FROM AI PROPOSAL)
  // ============================================================================

  getWebsites(): Observable<HttpResponse<unknown>> {
    return this.ok({
      items: this.websites,
      page: 1,
      pageSize: 50,
      totalItems: this.websites.length,
      totalPages: 1
    });
  }

  getWebsite(id: string): Observable<HttpResponse<WebsiteDto>> {
    const site = this.websites.find(w => w.id === id || w.slug === id);
    if (!site) {
      return this.problem(404, 'Sitio no encontrado', `No existe el sitio ${id}.`);
    }
    return this.ok(site);
  }

  checkSlugAvailability(slug: string, excludeId?: string): Observable<HttpResponse<{ available: boolean; slug: string }>> {
    const clean = this.slugify(slug);
    const taken = this.websites.some(w => w.slug === clean && w.id !== excludeId);
    return this.ok({ available: !taken && clean.length >= 3, slug: clean });
  }

  createWebsite(req: CreateWebsiteRequest): Observable<HttpResponse<WebsiteDto>> {
    const maxSites = this.subscription.plan.limits.websites;
    if (this.websites.length >= maxSites) {
      return this.problem(
        403,
        'Límite del plan alcanzado',
        `Tu plan ${this.subscription.plan.displayName} permite hasta ${maxSites} sitio(s). Actualiza tu plan para crear más.`
      );
    }

    const cleanSlug = this.slugify(req.slug || req.name);
    if (!cleanSlug || this.websites.some(w => w.slug === cleanSlug)) {
      return this.problem(409, 'Subdominio no disponible', `El subdominio "${cleanSlug}" ya está en uso o es inválido.`);
    }

    const template = this.templates.find(t => t.id === req.templateId);
    const now = new Date().toISOString();
    const websiteId = `site-${Date.now()}`;

    const createdPages: PageDto[] = template
      ? template.pages.map((tp, idx) => {
          const pageId = `${websiteId}-page-${idx + 1}`;
          return {
            id: pageId,
            websiteId,
            title: tp.title,
            slug: tp.slug,
            order: tp.order,
            isHome: tp.isHome,
            isPublished: false,
            seo: {
              title: tp.seo.defaultTitle || `${tp.title} | ${sanitizePlainText(req.name, 80)}`,
              description: tp.seo.defaultDescription || sanitizePlainText(req.description ?? '', 160),
              keywords: tp.seo.defaultKeywords ?? [],
              robots: 'index, follow',
              noIndex: false,
              customMetaTags: []
            },
            sections: tp.sections.map((ts, sIdx) => ({
              id: `${pageId}-sec-${sIdx + 1}`,
              pageId,
              type: ts.type,
              order: ts.order,
              name: ts.name,
              props: structuredClone(ts.props),
              styles: structuredClone(ts.styles),
              components: [],
              isVisible: true,
              createdAt: now,
              updatedAt: now
            })),
            createdAt: now,
            updatedAt: now
          };
        })
      : [
          {
            id: `${websiteId}-page-1`,
            websiteId,
            title: 'Inicio',
            slug: '',
            order: 0,
            isHome: true,
            isPublished: false,
            seo: {
              title: sanitizePlainText(req.name, 70),
              description: sanitizePlainText(req.description ?? '', 160),
              keywords: [],
              robots: 'index, follow',
              noIndex: false,
              customMetaTags: []
            },
            sections: [
              {
                id: `${websiteId}-sec-hero`,
                pageId: `${websiteId}-page-1`,
                type: 'hero',
                order: 0,
                name: 'Portada principal',
                props: {
                  headline: sanitizePlainText(req.name, 100),
                  subheadline: sanitizePlainText(req.description ?? 'Bienvenido a nuestro sitio web', 200),
                  ctaText: 'Contáctanos',
                  ctaHref: '#contacto',
                  accentColor: '#4F46E5'
                },
                styles: { padding: '4.5rem 2rem', backgroundColor: '#eef2ff' },
                components: [],
                isVisible: true,
                createdAt: now,
                updatedAt: now
              }
            ],
            createdAt: now,
            updatedAt: now
          }
        ];

    this.pages = [...this.pages, ...createdPages];

    const newSite: WebsiteDto = {
      id: websiteId,
      tenantId: this.tenant.id,
      name: sanitizePlainText(req.name, 100),
      slug: cleanSlug,
      description: req.description ? sanitizePlainText(req.description, 300) : '',
      templateId: template?.id,
      template,
      globalStyles: template ? structuredClone(template.globalStyles) : structuredClone(baseGlobalStyles),
      status: 'draft',
      seo: {
        defaultTitle: template?.seoDefaults.defaultTitle || sanitizePlainText(req.name, 70),
        defaultDescription: template?.seoDefaults.defaultDescription || sanitizePlainText(req.description ?? '', 160),
        defaultKeywords: template?.seoDefaults.defaultKeywords ?? [],
        robotsTxt: `User-agent: *\nAllow: /\nSitemap: https://${cleanSlug}.${environment.baseDomain}/sitemap.xml`,
        customMetaTags: []
      },
      settings: {
        defaultLanguage: 'es',
        languages: ['es'],
        enableAnalytics: false,
        enableComments: false,
        maintenanceMode: false
      },
      pages: createdPages.map(p => ({
        id: p.id,
        title: p.title,
        slug: p.slug,
        order: p.order,
        isHome: p.isHome,
        isPublished: p.isPublished,
        sectionsCount: p.sections.length,
        updatedAt: p.updatedAt
      })),
      stats: {
        totalViews: 0,
        uniqueVisitors: 0,
        totalLeads: 0,
        conversionRate: 0,
        avgSessionDuration: 0,
        topPages: [],
        viewsByDate: [],
        viewsByDevice: [],
        viewsByCountry: []
      },
      createdAt: now,
      updatedAt: now
    };

    this.websites = [newSite, ...this.websites];
    this.whatsappConfigs = [
      ...this.whatsappConfigs,
      {
        id: `wa-${Date.now()}`,
        websiteId,
        phoneNumber: '51999123456',
        defaultMessage: `Hola ${newSite.name}, quiero más información`,
        buttonText: 'WhatsApp',
        position: 'bottom-right',
        showOnMobile: true,
        showOnDesktop: true,
        prefillMessage: true,
        trackClicks: true,
        isActive: true,
        createdAt: now,
        updatedAt: now
      }
    ];

    return this.ok(newSite, 201);
  }

  createFromAiProposal(req: CreateSiteFromAiProposalRequest): Observable<HttpResponse<WebsiteDto>> {
    const maxSites = this.subscription.plan.limits.websites;
    if (this.websites.length >= maxSites) {
      return this.problem(403, 'Límite del plan alcanzado', 'Actualiza tu plan para crear más sitios.');
    }
    const cleanSlug = this.slugify(req.slug || req.siteName);
    if (!cleanSlug || this.websites.some(w => w.slug === cleanSlug)) {
      return this.problem(409, 'Subdominio no disponible', `El subdominio "${cleanSlug}" ya está en uso.`);
    }

    const now = new Date().toISOString();
    const websiteId = `site-${Date.now()}`;
    const proposal = req.proposal;

    const createdPages: PageDto[] = proposal.pages.map((pp, pIdx) => {
      const pageId = `${websiteId}-ai-page-${pIdx + 1}`;
      return {
        id: pageId,
        websiteId,
        title: sanitizePlainText(pp.title, 80),
        slug: pp.slug === '' ? '' : this.slugify(pp.slug),
        order: pIdx,
        isHome: pIdx === 0 || pp.slug === '',
        isPublished: false,
        seo: {
          title: sanitizePlainText(pp.seo?.title ?? pp.title, 70),
          description: sanitizePlainText(pp.seo?.description ?? proposal.seo.description ?? '', 160),
          keywords: pp.seo?.keywords ?? proposal.seo.keywords ?? [],
          robots: 'index, follow',
          noIndex: false,
          customMetaTags: []
        },
        sections: pp.sections.map((sec, sIdx) => ({
          id: `${pageId}-sec-${sIdx + 1}`,
          pageId,
          type: sec.type,
          order: sIdx,
          name: sec.title || sec.type,
          props: mapAiSectionProps(sec, req.siteName, proposal.palette),
          styles: {
            padding: sec.type === 'hero' ? '4.5rem 2rem' : '3.5rem 2rem',
            backgroundColor: sec.type === 'footer' ? '#0f172a' : proposal.palette.background
          },
          components: [],
          isVisible: true,
          createdAt: now,
          updatedAt: now
        })),
        createdAt: now,
        updatedAt: now
      };
    });

    this.pages = [...this.pages, ...createdPages];

    const newSite: WebsiteDto = {
      id: websiteId,
      tenantId: this.tenant.id,
      name: sanitizePlainText(req.siteName, 100),
      slug: cleanSlug,
      description: sanitizePlainText(proposal.seo.description ?? proposal.businessType, 300),
      globalStyles: {
        ...baseGlobalStyles,
        colors: {
          ...baseGlobalStyles.colors,
          primary: { ...baseGlobalStyles.colors.primary, 500: proposal.palette.primary, 600: proposal.palette.primary },
          secondary: { ...baseGlobalStyles.colors.secondary, 500: proposal.palette.secondary, 600: proposal.palette.secondary },
          accent: { ...baseGlobalStyles.colors.accent, 500: proposal.palette.accent, 600: proposal.palette.accent },
          background: { ...baseGlobalStyles.colors.background, primary: proposal.palette.background },
          text: { ...baseGlobalStyles.colors.text, primary: proposal.palette.text, link: proposal.palette.primary }
        }
      },
      status: 'draft',
      seo: {
        defaultTitle: sanitizePlainText(proposal.seo.title ?? req.siteName, 70),
        defaultDescription: sanitizePlainText(proposal.seo.description ?? '', 160),
        defaultKeywords: proposal.seo.keywords ?? [],
        robotsTxt: `User-agent: *\nAllow: /\nSitemap: https://${cleanSlug}.${environment.baseDomain}/sitemap.xml`,
        customMetaTags: []
      },
      settings: {
        defaultLanguage: 'es',
        languages: ['es'],
        enableAnalytics: false,
        enableComments: false,
        maintenanceMode: false
      },
      pages: createdPages.map(p => ({
        id: p.id,
        title: p.title,
        slug: p.slug,
        order: p.order,
        isHome: p.isHome,
        isPublished: false,
        sectionsCount: p.sections.length,
        updatedAt: now
      })),
      stats: {
        totalViews: 0,
        uniqueVisitors: 0,
        totalLeads: 0,
        conversionRate: 0,
        avgSessionDuration: 0,
        topPages: [],
        viewsByDate: [],
        viewsByDevice: [],
        viewsByCountry: []
      },
      createdAt: now,
      updatedAt: now
    };

    this.websites = [newSite, ...this.websites];
    return this.ok(newSite, 201);
  }

  updateWebsite(id: string, req: UpdateWebsiteRequest): Observable<HttpResponse<WebsiteDto>> {
    const idx = this.websites.findIndex(w => w.id === id);
    if (idx === -1) {
      return this.problem(404, 'Sitio no encontrado', 'El sitio no existe.');
    }
    const existing = this.websites[idx];
    const updated: WebsiteDto = {
      ...existing,
      name: req.name ? sanitizePlainText(req.name, 100) : existing.name,
      slug: req.slug ? this.slugify(req.slug) : existing.slug,
      description: req.description !== undefined ? sanitizePlainText(req.description, 300) : existing.description,
      seo: req.seo ? { ...existing.seo, ...req.seo } : existing.seo,
      settings: req.settings ? { ...existing.settings, ...req.settings } : existing.settings,
      updatedAt: new Date().toISOString()
    };
    this.websites[idx] = updated;
    return this.ok(updated);
  }

  cloneWebsite(id: string, req: CloneWebsiteRequest): Observable<HttpResponse<WebsiteDto>> {
    const source = this.websites.find(w => w.id === id);
    if (!source) {
      return this.problem(404, 'Sitio no encontrado', 'El sitio origen no existe.');
    }
    const maxSites = this.subscription.plan.limits.websites;
    if (this.websites.length >= maxSites) {
      return this.problem(403, 'Límite del plan alcanzado', 'No puedes duplicar más sitios en tu plan actual.');
    }
    const cleanSlug = this.slugify(req.slug || `${source.slug}-copia`);
    const now = new Date().toISOString();
    const newId = `site-${Date.now()}`;

    const sourcePages = this.pages.filter(p => p.websiteId === source.id);
    const clonedPages = sourcePages.map((p, idx) => {
      const pageId = `${newId}-page-${idx + 1}`;
      return {
        ...structuredClone(p),
        id: pageId,
        websiteId: newId,
        isPublished: false,
        sections: p.sections.map((s, sIdx) => ({
          ...structuredClone(s),
          id: `${pageId}-sec-${sIdx + 1}`,
          pageId
        })),
        createdAt: now,
        updatedAt: now
      };
    });
    this.pages = [...this.pages, ...clonedPages];

    const clone: WebsiteDto = {
      ...structuredClone(source),
      id: newId,
      name: sanitizePlainText(req.name || `${source.name} (Copia)`, 100),
      slug: cleanSlug,
      status: 'draft',
      publishedUrl: undefined,
      publishedAt: undefined,
      customDomain: undefined,
      customDomainStatus: undefined,
      sslStatus: undefined,
      pages: clonedPages.map(p => ({
        id: p.id,
        title: p.title,
        slug: p.slug,
        order: p.order,
        isHome: p.isHome,
        isPublished: false,
        sectionsCount: p.sections.length,
        updatedAt: now
      })),
      createdAt: now,
      updatedAt: now
    };
    this.websites = [clone, ...this.websites];
    return this.ok(clone, 201);
  }

  deleteWebsite(id: string): Observable<HttpResponse<void>> {
    this.websites = this.websites.filter(w => w.id !== id);
    this.pages = this.pages.filter(p => p.websiteId !== id);
    return this.ok(undefined, 204);
  }

  publishWebsite(id: string): Observable<HttpResponse<WebsiteDto>> {
    const idx = this.websites.findIndex(w => w.id === id);
    if (idx === -1) {
      return this.problem(404, 'Sitio no encontrado', 'No existe el sitio a publicar.');
    }
    const now = new Date().toISOString();
    const site = this.websites[idx];
    const updated: WebsiteDto = {
      ...site,
      status: 'published',
      publishedUrl: `https://${site.slug}.${environment.baseDomain}`,
      publishedAt: now,
      updatedAt: now,
      pages: site.pages.map(p => ({ ...p, isPublished: true, updatedAt: now }))
    };
    this.websites[idx] = updated;
    this.pages = this.pages.map(p =>
      p.websiteId === id ? { ...p, isPublished: true, publishedAt: now, updatedAt: now } : p
    );
    return this.ok(updated);
  }

  unpublishWebsite(id: string): Observable<HttpResponse<WebsiteDto>> {
    const idx = this.websites.findIndex(w => w.id === id);
    if (idx === -1) {
      return this.problem(404, 'Sitio no encontrado', 'El sitio no existe.');
    }
    const now = new Date().toISOString();
    const updated: WebsiteDto = {
      ...this.websites[idx],
      status: 'unpublished',
      updatedAt: now
    };
    this.websites[idx] = updated;
    return this.ok(updated);
  }

  connectDomain(id: string, req: ConnectDomainRequest): Observable<HttpResponse<DomainVerificationResultDto>> {
    const idx = this.websites.findIndex(w => w.id === id);
    if (idx === -1) {
      return this.problem(404, 'Sitio no encontrado', 'El sitio no existe.');
    }
    if (this.subscription.plan.limits.customDomains <= 0) {
      return this.problem(
        403,
        'Plan insuficiente',
        'Tu plan Gratis no incluye dominios propios. Cambia a Pro o Business.'
      );
    }
    const domain = req.customDomain.trim().toLowerCase().replace(/^https?:\/\//, '').replace(/\/.*$/, '');
    const token = `buildy-verify-${id.slice(-6)}`;
    this.websites[idx] = {
      ...this.websites[idx],
      customDomain: domain,
      customDomainStatus: 'pending',
      customDomainVerificationToken: token,
      sslStatus: 'pending',
      updatedAt: new Date().toISOString()
    };
    return this.ok<DomainVerificationResultDto>({
      customDomain: domain,
      status: 'pending',
      sslStatus: 'pending',
      verificationRecord: {
        type: 'TXT',
        name: `_buildy-verify.${domain}`,
        value: token
      }
    });
  }

  verifyDomain(id: string): Observable<HttpResponse<DomainVerificationResultDto>> {
    const idx = this.websites.findIndex(w => w.id === id);
    if (idx === -1 || !this.websites[idx].customDomain) {
      return this.problem(404, 'Dominio no configurado', 'Conecta un dominio primero.');
    }
    const now = new Date().toISOString();
    const domain = this.websites[idx].customDomain!;
    const token = this.websites[idx].customDomainVerificationToken || 'buildy-verify';
    this.websites[idx] = {
      ...this.websites[idx],
      customDomainStatus: 'verified',
      sslStatus: 'active',
      updatedAt: now
    };
    return this.ok<DomainVerificationResultDto>({
      customDomain: domain,
      status: 'verified',
      sslStatus: 'active',
      verificationRecord: {
        type: 'TXT',
        name: `_buildy-verify.${domain}`,
        value: token
      },
      verifiedAt: now
    });
  }

  // ============================================================================
  // PAGES & SECTIONS
  // ============================================================================

  getPages(websiteId: string): Observable<HttpResponse<unknown>> {
    const sitePages = this.pages
      .filter(p => p.websiteId === websiteId)
      .sort((a, b) => a.order - b.order);
    return this.ok({
      items: sitePages,
      page: 1,
      pageSize: 50,
      totalItems: sitePages.length,
      totalPages: 1
    });
  }

  getPage(pageId: string): Observable<HttpResponse<PageDto>> {
    const page = this.pages.find(p => p.id === pageId);
    if (!page) {
      return this.problem(404, 'Página no encontrada', 'La página solicitada no existe.');
    }
    return this.ok(page);
  }

  createPage(websiteId: string, req: CreatePageRequest): Observable<HttpResponse<PageDto>> {
    const sitePages = this.pages.filter(p => p.websiteId === websiteId);
    const maxPages = this.subscription.plan.limits.pagesPerWebsite;
    if (sitePages.length >= maxPages) {
      return this.problem(
        403,
        'Límite de páginas alcanzado',
        `Tu plan permite hasta ${maxPages} páginas por sitio.`
      );
    }
    const now = new Date().toISOString();
    const page: PageDto = {
      id: `page-${Date.now()}`,
      websiteId,
      title: sanitizePlainText(req.title, 80),
      slug: req.isHome ? '' : this.slugify(req.slug || req.title),
      description: req.description ? sanitizePlainText(req.description, 200) : '',
      order: sitePages.length,
      isHome: Boolean(req.isHome),
      isPublished: false,
      seo: {
        title: sanitizePlainText(req.title, 70),
        description: sanitizePlainText(req.description ?? '', 160),
        keywords: [],
        robots: 'index, follow',
        noIndex: false,
        customMetaTags: []
      },
      sections: [],
      createdAt: now,
      updatedAt: now
    };
    this.pages = [...this.pages, page];
    this.syncWebsitePageSummary(websiteId);
    return this.ok(page, 201);
  }

  updatePage(pageId: string, req: UpdatePageRequest): Observable<HttpResponse<PageDto>> {
    const idx = this.pages.findIndex(p => p.id === pageId);
    if (idx === -1) {
      return this.problem(404, 'Página no encontrada', 'La página no existe.');
    }
    const current = this.pages[idx];
    if (req.slug !== undefined && !current.isHome) {
      const nextSlug = this.slugify(req.slug);
      const taken = this.pages.some(p => p.id !== pageId && p.websiteId === current.websiteId && p.slug === nextSlug);
      if (taken) {
        return this.problem(409, 'Sites.PageSlugAlreadyInUse', 'Otra página de este sitio ya usa esa URL.');
      }
    }
    const updated: PageDto = {
      ...current,
      title: req.title !== undefined ? sanitizePlainText(req.title, 80) : current.title,
      slug: req.slug !== undefined ? (current.isHome ? '' : this.slugify(req.slug)) : current.slug,
      description: req.description !== undefined ? sanitizePlainText(req.description, 200) : current.description,
      seo: req.seo ? { ...current.seo, ...req.seo } : current.seo,
      isPublished: req.isPublished ?? current.isPublished,
      updatedAt: new Date().toISOString()
    };
    this.pages[idx] = updated;
    this.syncWebsitePageSummary(updated.websiteId);
    return this.ok(updated);
  }

  savePageSections(pageId: string, sections: SectionDto[]): Observable<HttpResponse<PageDto>> {
    const idx = this.pages.findIndex(p => p.id === pageId);
    if (idx === -1) {
      return this.problem(404, 'Página no encontrada', 'La página no existe.');
    }
    // ObjectsPerWebsite: saves that add canvas objects over the plan limit are refused (403).
    const websiteId = this.pages[idx].websiteId;
    const limit = this.subscription.plan.limits.objectsPerWebsite;
    const added = countSectionObjects(sections) - countSectionObjects(this.pages[idx].sections ?? []);
    if (limit !== undefined && added > 0 && this.countCanvasObjects(websiteId) + added > limit) {
      return this.problem(403, 'Sites.PlanLimitExceeded',
        `The ${this.subscription.plan.name} plan allows ${limit} objects per website; adding ${added} more would exceed the ObjectsPerWebsite limit.`);
    }
    const now = new Date().toISOString();
    const updated: PageDto = {
      ...this.pages[idx],
      sections: sections.map((s, i) => ({ ...s, order: i, updatedAt: now })),
      updatedAt: now
    };
    this.pages[idx] = updated;
    this.syncWebsitePageSummary(updated.websiteId);
    return this.ok(updated);
  }

  /** GET /sites/websites/{id}/canvas-objects/usage */
  getCanvasObjectUsage(websiteId: string): Observable<HttpResponse<CanvasObjectUsageDto>> {
    const plan = this.subscription.plan;
    const limit = plan.limits.objectsPerWebsite ?? null;
    const current = this.countCanvasObjects(websiteId);
    return this.ok<CanvasObjectUsageDto>({
      websiteId,
      current,
      limit,
      planName: plan.displayName ?? plan.name,
      canAdd: limit === null || current < limit
    });
  }

  private countCanvasObjects(websiteId: string): number {
    return this.pages
      .filter(p => p.websiteId === websiteId)
      .reduce((sum, p) => sum + countSectionObjects(p.sections ?? []), 0);
  }

  // ============================================================================
  // MEDIA, FORMS, LEADS, WHATSAPP
  // ============================================================================

  getMedia(websiteId?: string): Observable<HttpResponse<unknown>> {
    const filtered = websiteId
      ? this.mediaFiles.filter(m => !m.websiteId || m.websiteId === websiteId)
      : this.mediaFiles;
    return this.ok({
      items: filtered,
      page: 1,
      pageSize: 50,
      totalItems: filtered.length,
      totalPages: 1
    });
  }

  uploadMedia(file: File, websiteId?: string, alt?: string): Observable<HttpResponse<MediaFileDto>> {
    const validationError = validateMediaFile(file);
    if (validationError) {
      return this.problem(422, 'Archivo inválido', validationError);
    }

    const currentBytes = this.mediaFiles.reduce((acc, m) => acc + m.size, 0);
    const maxBytes = this.subscription.plan.limits.storageMb * 1024 * 1024;
    if (currentBytes + file.size > maxBytes) {
      return this.problem(
        403,
        'Cuota de almacenamiento excedida',
        `Tu plan permite hasta ${this.subscription.plan.limits.storageMb} MB.`
      );
    }

    const safeName = sanitizePlainText(file.name, 100) || `imagen-${Date.now()}.png`;
    const colorPalette = ['059669', '2563EB', 'DC2626', '7C3AED', 'EA580C'];
    const color = colorPalette[this.mediaFiles.length % colorPalette.length];
    const previewUrl = `https://placehold.co/800x500/${color}/FFFFFF?text=${encodeURIComponent(safeName)}`;

    const media: MediaFileDto = {
      id: `media-${Date.now()}`,
      tenantId: this.tenant.id,
      websiteId,
      fileName: `${this.tenant.id}/${websiteId ?? 'shared'}/${Date.now()}-${safeName}`,
      originalName: safeName,
      mimeType: file.type,
      size: file.size,
      url: previewUrl,
      thumbnailUrl: previewUrl,
      folder: websiteId ?? 'general',
      tags: ['upload'],
      alt: alt ? sanitizePlainText(alt, 140) : safeName,
      isPublic: true,
      uploadedBy: this.user.id,
      createdAt: new Date().toISOString()
    };

    this.mediaFiles = [media, ...this.mediaFiles];
    return this.ok(media, 201);
  }

  deleteMedia(id: string): Observable<HttpResponse<void>> {
    this.mediaFiles = this.mediaFiles.filter(m => m.id !== id);
    return this.ok(undefined, 204);
  }

  getLeads(websiteId?: string): Observable<HttpResponse<unknown>> {
    const filtered = websiteId
      ? this.leads.filter(l => l.websiteId === websiteId)
      : this.leads;
    return this.ok({
      items: filtered,
      page: 1,
      pageSize: 50,
      totalItems: filtered.length,
      totalPages: 1
    });
  }

  submitPublicLead(req: CreateLeadRequest): Observable<HttpResponse<LeadDto>> {
    const maxLeads = this.subscription.plan.limits.leadsPerMonth;
    if (this.leads.length >= maxLeads) {
      return this.problem(403, 'Límite mensual de leads alcanzado', 'Actualiza tu plan para recibir más leads.');
    }

    const sanitizedData: Record<string, unknown> = {};
    for (const [key, val] of Object.entries(req.data ?? {})) {
      sanitizedData[sanitizePlainText(key, 60)] = sanitizePlainText(String(val ?? ''), 500);
    }

    const now = new Date().toISOString();
    const lead: LeadDto = {
      id: `lead-${Date.now()}`,
      websiteId: req.websiteId,
      pageId: req.pageId,
      formId: req.formId,
      data: sanitizedData,
      source: req.source,
      status: 'new',
      createdAt: now,
      updatedAt: now
    };
    this.leads = [lead, ...this.leads];
    return this.ok(lead, 201);
  }

  getForms(websiteId?: string): Observable<HttpResponse<FormDto[]>> {
    const filtered = websiteId ? this.forms.filter(f => f.websiteId === websiteId) : this.forms;
    return this.ok(filtered);
  }

  getWhatsAppConfig(websiteId: string): Observable<HttpResponse<WhatsAppConfigDto>> {
    const found = this.whatsappConfigs.find(w => w.websiteId === websiteId) ?? {
      ...mockWhatsAppConfig,
      websiteId
    };
    return this.ok(found);
  }

  updateWhatsAppConfig(websiteId: string, req: UpdateWhatsAppConfigRequest): Observable<HttpResponse<WhatsAppConfigDto>> {
    const idx = this.whatsappConfigs.findIndex(w => w.websiteId === websiteId);
    const now = new Date().toISOString();
    const base = idx >= 0 ? this.whatsappConfigs[idx] : { ...mockWhatsAppConfig, id: `wa-${Date.now()}`, websiteId };
    const updated: WhatsAppConfigDto = {
      ...base,
      ...req,
      phoneNumber: req.phoneNumber ? req.phoneNumber.replace(/[^\d+]/g, '') : base.phoneNumber,
      defaultMessage: req.defaultMessage !== undefined ? sanitizePlainText(req.defaultMessage, 300) : base.defaultMessage,
      buttonText: req.buttonText !== undefined ? sanitizePlainText(req.buttonText, 50) : base.buttonText,
      updatedAt: now
    };
    if (idx >= 0) {
      this.whatsappConfigs[idx] = updated;
    } else {
      this.whatsappConfigs = [...this.whatsappConfigs, updated];
    }
    return this.ok(updated);
  }

  // ============================================================================
  // LABY AI
  // ============================================================================

  generateAiSiteDraft(req: AiSiteDraftRequest): Observable<HttpResponse<AiSiteDraftProposal>> {
    if (this.aiUsage.remaining <= 0) {
      return this.problem(429, 'Créditos de Laby AI agotados', 'Has alcanzado tu límite mensual de generaciones.');
    }

    const description = sanitizePlainText(req.businessDescription, 500);
    if (!description) {
      return this.problem(422, 'Descripción requerida', 'Cuéntale a Laby AI sobre tu negocio.');
    }

    this.aiUsage = {
      ...this.aiUsage,
      current: this.aiUsage.current + 1,
      remaining: Math.max(0, this.aiUsage.remaining - 1)
    };

    const lower = description.toLowerCase();
    const guessedName = this.inferBusinessName(description);
    const isFood = lower.includes('restaur') || lower.includes('comida') || lower.includes('café') || lower.includes('pan');
    const isVet = lower.includes('veterin') || lower.includes('mascot');

    const proposal: AiSiteDraftProposal = {
      ...structuredClone(mockAiSiteDraftProposal),
      businessName: guessedName,
      businessType: isFood ? 'Gastronomía y Restaurante' : isVet ? 'Salud Veterinaria' : 'Negocio Local / Servicios',
      designNotes: `Propuesta generada en tono ${req.tone ?? 'profesional'} (${req.language ?? 'es'}) enfocada en conversión por WhatsApp y formularios.`,
      seo: {
        title: `${guessedName} | Soluciones y Atención Personalizada`,
        description: description.slice(0, 155),
        keywords: description
          .split(/\s+/)
          .filter(w => w.length > 4)
          .slice(0, 5)
      },
      pages: mockAiSiteDraftProposal.pages.map((p, idx) =>
        idx === 0
          ? {
              ...p,
              seo: {
                title: `Inicio | ${guessedName}`,
                description: description.slice(0, 155),
                keywords: [guessedName.toLowerCase()]
              },
              sections: p.sections.map(s =>
                s.type === 'hero'
                  ? {
                      ...s,
                      title: `${guessedName}: calidad y confianza`,
                      body: description
                    }
                  : s.type === 'footer'
                    ? { ...s, title: guessedName, props: { copyright: `© 2026 ${guessedName}` } }
                    : s
              )
            }
          : p
      )
    };

    return this.ok(proposal);
  }

  getAiUsage(): Observable<HttpResponse<AiUsageDto>> {
    return this.ok(this.aiUsage);
  }

  // ============================================================================
  // HELPERS
  // ============================================================================

  private syncWebsitePageSummary(websiteId: string): void {
    const siteIdx = this.websites.findIndex(w => w.id === websiteId);
    if (siteIdx === -1) return;
    const sitePages = this.pages
      .filter(p => p.websiteId === websiteId)
      .sort((a, b) => a.order - b.order);
    this.websites[siteIdx] = {
      ...this.websites[siteIdx],
      pages: sitePages.map(p => ({
        id: p.id,
        title: p.title,
        slug: p.slug,
        order: p.order,
        isHome: p.isHome,
        isPublished: p.isPublished,
        sectionsCount: p.sections.length,
        updatedAt: p.updatedAt
      })),
      updatedAt: new Date().toISOString()
    };
  }

  private slugify(text: string): string {
    return text
      .toLowerCase()
      .normalize('NFD')
      .replace(/[\u0300-\u036f]/g, '')
      .replace(/[^a-z0-9]+/g, '-')
      .replace(/^-+|-+$/g, '')
      .slice(0, 60);
  }

  private inferBusinessName(description: string): string {
    const words = description
      .replace(/[^\w\sáéíóúñ]/gi, '')
      .split(/\s+/)
      .filter(w => w.length > 2)
      .slice(0, 3);
    if (words.length === 0) return 'Mi Negocio Buildy';
    return words.map(w => w.charAt(0).toUpperCase() + w.slice(1)).join(' ');
  }
}
