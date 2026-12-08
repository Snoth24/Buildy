/**
 * Adapters between the real Buildy API contracts (src/backend, docs/api, docs/sites/api.md) and the
 * portal models in core/models. The portal models were written against the mock interceptor, so the
 * shapes differ: plan codes instead of ids, JSON stored as text, `*Utc` dates, flat page SEO, arrays
 * instead of pages of results. BuildyApiService applies these only when environment.useMocks is
 * false; with mocks, responses already have the portal shape.
 *
 * Pure functions: no Angular, easy to test (api-mappers.spec.ts).
 */

import {
  DashboardStatsDto,
  GlobalStylesDto,
  PageDto,
  PageSummaryDto,
  PaginatedResponse,
  PlanDto,
  PlanLimitsDto,
  SectionDto,
  SeoSettingsDto,
  SubscriptionDto,
  SubscriptionStatus,
  TemplateCategory,
  TemplateDto,
  TemplatePageDto,
  WebsiteDto,
  WebsiteSettingsDto,
  WebsiteStatsDto
} from '../models';

// ---- API shapes (only the fields the portal reads) ---------------------------------------

export interface ApiPlan {
  id: string;
  code: string;
  name: string;
  monthlyPriceMinorUnits: number;
  currency: string;
  limits: Record<string, number>;
}

export interface ApiSubscription {
  id: string;
  planCode: string;
  status: string;
  currentPeriodStart: string;
  currentPeriodEnd: string;
  cancelAtPeriodEnd: boolean;
  pendingPlanCode?: string | null;
  pendingPaymentReference?: string | null;
  paymentInstructions?: string | null;
}

export interface ApiChangeResult {
  subscription: ApiSubscription;
  payment?: unknown;
}

export interface ApiTemplate {
  id: string;
  name: string;
  displayName: string;
  description: string;
  category: string;
  tagsJson: string;
  previewImageUrl: string;
  thumbnailUrl: string;
  globalStylesJson: string;
  seoDefaultsJson: string;
  pagesJson: string;
  isSystem: boolean;
  version: string;
}

export interface ApiPageSummary {
  id: string;
  title: string;
  slug: string;
  order: number;
  isHome: boolean;
  isPublished: boolean;
  sectionsCount: number;
  updatedAtUtc: string;
}

export interface ApiWebsite {
  id: string;
  tenantId: string;
  name: string;
  slug: string;
  description?: string | null;
  templateId?: string | null;
  status: string;
  publishedUrl?: string | null;
  customDomain?: string | null;
  customDomainStatus?: string | null;
  sslStatus?: string | null;
  globalStylesJson?: string;
  seoJson?: string;
  settingsJson?: string;
  pagesCount?: number;
  createdAtUtc: string;
  updatedAtUtc: string;
  publishedAtUtc?: string | null;
  pages?: ApiPageSummary[];
}

export interface ApiSection {
  id: string;
  pageId: string;
  type: string;
  order: number;
  name?: string | null;
  props: Record<string, unknown> | null;
  styles: Record<string, unknown> | null;
  isVisible: boolean;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface ApiPage {
  id: string;
  websiteId: string;
  title: string;
  slug: string;
  description?: string | null;
  order: number;
  isHome: boolean;
  isPublished: boolean;
  seoTitle: string;
  seoDescription: string;
  seoKeywords: string;
  noIndex: boolean;
  createdAtUtc: string;
  updatedAtUtc: string;
  publishedAtUtc?: string | null;
  sections: ApiSection[];
  ogImageUrl?: string | null;
}

export interface ApiPaginated<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalItems: number;
  totalPages: number;
}

export interface ApiDashboardStats {
  totalWebsites: number;
  publishedWebsites: number;
  draftWebsites: number;
  totalLeads: number;
  totalMediaFiles: number;
  totalMediaBytes: number;
}

// ---- helpers ------------------------------------------------------------------------------

/** Parses a JSON text column; anything invalid or of another kind returns the fallback. */
export function parseJson<T>(text: string | null | undefined, fallback: T): T {
  if (!text) return fallback;
  try {
    const value = JSON.parse(text) as unknown;
    if (value === null || typeof value !== typeof fallback || Array.isArray(value) !== Array.isArray(fallback)) {
      return fallback;
    }
    return value as T;
  } catch {
    return fallback;
  }
}

const opt = <T>(value: T | null | undefined): T | undefined => (value === null ? undefined : value);

export function toPaginated<T>(items: T[]): PaginatedResponse<T> {
  return { items, page: 1, pageSize: items.length, totalItems: items.length, totalPages: 1 };
}

export function mapPaginated<A, P>(res: ApiPaginated<A>, map: (item: A) => P): PaginatedResponse<P> {
  return { ...res, items: res.items.map(map) };
}

// ---- billing ------------------------------------------------------------------------------

const POPULAR_PLAN = 'pro';

export function mapPlanLimits(limits: Record<string, number> | null | undefined): PlanLimitsDto {
  const l = limits ?? {};
  return {
    websites: l['Websites'] ?? 0,
    pagesPerWebsite: l['PagesPerWebsite'] ?? 0,
    storageMb: l['StorageMb'] ?? 0,
    aiCreditsPerMonth: l['AiGenerationsPerMonth'] ?? 0,
    customDomains: l['CustomDomains'] ?? 0,
    teamMembers: l['TeamMembers'] ?? 1,
    leadsPerMonth: l['LeadsPerMonth'] ?? 0,
    formSubmissionsPerMonth: l['LeadsPerMonth'] ?? 0,
    objectsPerWebsite: l['ObjectsPerWebsite']
  };
}

/** The portal identifies plans by `id`, the API by `code`: `id` is the code here. */
export function mapPlan(plan: ApiPlan): PlanDto {
  const monthly = plan.monthlyPriceMinorUnits / 100;
  return {
    id: plan.code,
    name: plan.code,
    displayName: plan.name,
    priceMonthly: monthly,
    priceYearly: monthly * 12,
    currency: plan.currency,
    features: [],
    limits: mapPlanLimits(plan.limits),
    isPopular: plan.code === POPULAR_PLAN,
    isActive: true
  };
}

export function mapSubscriptionStatus(status: string): SubscriptionStatus {
  switch (status.toLowerCase()) {
    case 'active': return 'active';
    case 'trialing': return 'trialing';
    case 'pastdue':
    case 'past_due': return 'past_due';
    case 'canceled':
    case 'cancelled': return 'canceled';
    case 'pendingpayment':
    case 'pending_payment':
    case 'incomplete': return 'incomplete';
    default: return 'active';
  }
}

/** `plans` (already mapped) fills in the plan object; an unknown code gets a minimal plan. */
export function mapSubscription(sub: ApiSubscription, plans: PlanDto[]): SubscriptionDto {
  const plan = plans.find(p => p.id === sub.planCode) ?? {
    id: sub.planCode,
    name: sub.planCode,
    displayName: sub.planCode,
    priceMonthly: 0,
    priceYearly: 0,
    currency: 'PEN',
    features: [],
    limits: mapPlanLimits({}),
    isPopular: false,
    isActive: true
  };
  return {
    id: sub.id,
    tenantId: '',
    planId: plan.id,
    plan,
    status: mapSubscriptionStatus(sub.status),
    billingCycle: 'monthly',
    currentPeriodStart: sub.currentPeriodStart,
    currentPeriodEnd: sub.currentPeriodEnd,
    cancelAtPeriodEnd: sub.cancelAtPeriodEnd,
    createdAt: sub.currentPeriodStart
  };
}

// ---- templates ----------------------------------------------------------------------------

const TEMPLATE_CATEGORIES: TemplateCategory[] = [
  'business', 'portfolio', 'restaurant', 'medical', 'services', 'retail', 'landing', 'other'
];

interface ApiTemplatePage {
  title?: string;
  slug?: string;
  isHome?: boolean;
  sections?: { type?: string; name?: string; propsJson?: string; stylesJson?: string }[];
}

export function emptySeo(): SeoSettingsDto {
  return { defaultTitle: '', defaultDescription: '', defaultKeywords: [], customMetaTags: [] };
}

export function mapTemplate(tpl: ApiTemplate): TemplateDto {
  const category = (TEMPLATE_CATEGORIES as string[]).includes(tpl.category)
    ? (tpl.category as TemplateCategory)
    : 'other';
  const pages = parseJson<ApiTemplatePage[]>(tpl.pagesJson, []).map((page, pageIndex): TemplatePageDto => ({
    id: `${tpl.id}-p${pageIndex}`,
    title: page.title ?? '',
    slug: page.slug ?? '',
    order: pageIndex,
    isHome: page.isHome ?? pageIndex === 0,
    sections: (page.sections ?? []).map((section, sectionIndex) => ({
      id: `${tpl.id}-p${pageIndex}-s${sectionIndex}`,
      type: (section.type ?? 'text') as TemplatePageDto['sections'][number]['type'],
      order: sectionIndex,
      name: section.name,
      props: parseJson<Record<string, unknown>>(section.propsJson, {}),
      styles: parseJson<Record<string, unknown>>(section.stylesJson, {}) as TemplatePageDto['sections'][number]['styles'],
      components: []
    })),
    seo: emptySeo()
  }));

  return {
    id: tpl.id,
    name: tpl.name,
    displayName: tpl.displayName,
    description: tpl.description,
    category,
    tags: parseJson<string[]>(tpl.tagsJson, []),
    previewImageUrl: tpl.previewImageUrl,
    thumbnailUrl: tpl.thumbnailUrl,
    isSystem: tpl.isSystem,
    isActive: true,
    version: tpl.version,
    pages,
    globalStyles: parseJson<Record<string, unknown>>(tpl.globalStylesJson, {}) as unknown as GlobalStylesDto,
    seoDefaults: { ...emptySeo(), ...parseJson<Partial<SeoSettingsDto>>(tpl.seoDefaultsJson, {}) },
    createdAt: '',
    updatedAt: ''
  };
}

// ---- websites -----------------------------------------------------------------------------

const EMPTY_STATS: WebsiteStatsDto = {
  totalViews: 0,
  uniqueVisitors: 0,
  totalLeads: 0,
  conversionRate: 0,
  avgSessionDuration: 0,
  topPages: [],
  viewsByDate: [],
  viewsByDevice: [],
  viewsByCountry: []
};

const DEFAULT_SETTINGS: WebsiteSettingsDto = {
  defaultLanguage: 'es',
  languages: ['es'],
  enableAnalytics: false,
  enableComments: false,
  maintenanceMode: false
};

export function mapPageSummary(page: ApiPageSummary): PageSummaryDto {
  return {
    id: page.id,
    title: page.title,
    slug: page.slug,
    order: page.order,
    isHome: page.isHome,
    isPublished: page.isPublished,
    sectionsCount: page.sectionsCount,
    updatedAt: page.updatedAtUtc
  };
}

/** Works for both WebsiteDto and WebsiteListItemDto (the list has no JSON columns nor pages). */
export function mapWebsite(site: ApiWebsite): WebsiteDto {
  return {
    id: site.id,
    tenantId: site.tenantId,
    name: site.name,
    slug: site.slug,
    description: opt(site.description),
    templateId: opt(site.templateId),
    status: site.status.toLowerCase() as WebsiteDto['status'],
    publishedUrl: opt(site.publishedUrl),
    customDomain: opt(site.customDomain),
    customDomainStatus: (site.customDomainStatus?.toLowerCase() || undefined) as WebsiteDto['customDomainStatus'],
    sslStatus: (site.sslStatus?.toLowerCase() || undefined) as WebsiteDto['sslStatus'],
    globalStyles: parseJson<Record<string, unknown>>(site.globalStylesJson, {}) as unknown as GlobalStylesDto,
    seo: { ...emptySeo(), ...parseJson<Partial<SeoSettingsDto>>(site.seoJson, {}) },
    settings: { ...DEFAULT_SETTINGS, ...parseJson<Partial<WebsiteSettingsDto>>(site.settingsJson, {}) },
    pages: (site.pages ?? []).map(mapPageSummary),
    pagesCount: site.pagesCount ?? site.pages?.length ?? 0,
    stats: { ...EMPTY_STATS },
    createdAt: site.createdAtUtc,
    updatedAt: site.updatedAtUtc,
    publishedAt: opt(site.publishedAtUtc)
  };
}

// ---- pages --------------------------------------------------------------------------------

export function mapSection(section: ApiSection): SectionDto {
  return {
    id: section.id,
    pageId: section.pageId,
    type: section.type as SectionDto['type'],
    order: section.order,
    name: opt(section.name),
    props: section.props ?? {},
    styles: (section.styles ?? {}) as SectionDto['styles'],
    components: [],
    isVisible: section.isVisible,
    createdAt: section.createdAtUtc,
    updatedAt: section.updatedAtUtc
  };
}

export function mapPage(page: ApiPage): PageDto {
  const keywords = (page.seoKeywords ?? '')
    .split(',')
    .map(k => k.trim())
    .filter(Boolean);
  return {
    id: page.id,
    websiteId: page.websiteId,
    title: page.title,
    slug: page.slug,
    description: opt(page.description),
    order: page.order,
    isHome: page.isHome,
    isPublished: page.isPublished,
    seo: {
      title: page.seoTitle ?? '',
      description: page.seoDescription ?? '',
      keywords,
      noIndex: page.noIndex,
      ogImageUrl: opt(page.ogImageUrl),
      customMetaTags: []
    },
    sections: [...(page.sections ?? [])].sort((a, b) => a.order - b.order).map(mapSection),
    createdAt: page.createdAtUtc,
    updatedAt: page.updatedAtUtc,
    publishedAt: opt(page.publishedAtUtc)
  };
}

// ---- dashboard ----------------------------------------------------------------------------

const usage = (current: number, limit: number) => ({
  current,
  limit,
  percentage: limit > 0 ? Math.min(100, Math.round((current / limit) * 100)) : 0
});

/** The API only has Sites counters: the rest comes from the subscription or stays at zero. */
export function mapDashboardStats(stats: ApiDashboardStats, subscription: SubscriptionDto): DashboardStatsDto {
  const limits = subscription.plan.limits;
  const usedMb = Math.round((stats.totalMediaBytes / (1024 * 1024)) * 10) / 10;
  return {
    websites: {
      total: stats.totalWebsites,
      published: stats.publishedWebsites,
      draft: stats.draftWebsites,
      totalViews: 0,
      totalLeads: stats.totalLeads,
      conversionRate: 0
    },
    leads: {
      total: stats.totalLeads,
      new: stats.totalLeads,
      contacted: 0,
      converted: 0,
      thisMonth: 0,
      lastMonth: 0,
      growth: 0
    },
    subscription: {
      planName: subscription.plan.name,
      planDisplayName: subscription.plan.displayName,
      status: subscription.status,
      currentPeriodEnd: subscription.currentPeriodEnd,
      limits,
      usage: {
        websites: usage(stats.totalWebsites, limits.websites),
        storage: usage(usedMb, limits.storageMb),
        aiCredits: usage(0, limits.aiCreditsPerMonth),
        leads: usage(stats.totalLeads, limits.leadsPerMonth),
        teamMembers: usage(1, limits.teamMembers)
      }
    },
    aiUsage: { creditsUsed: 0, creditsLimit: limits.aiCreditsPerMonth, requestsCount: 0, byFeature: {} },
    storage: { usedMb, limitMb: limits.storageMb, percentage: usage(usedMb, limits.storageMb).percentage, byType: {} },
    recentActivity: []
  };
}
