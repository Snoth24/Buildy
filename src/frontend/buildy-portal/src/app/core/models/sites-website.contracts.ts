/**
 * Sites API Contracts - Website & Template
 */

import { PaginatedResponse } from './common.types';
import { MediaFileDto } from './sites-media-leads.contracts';
import { MetaTagDto, SectionType, ComponentType } from './sites-page.contracts';
import { GlobalStylesDto, SectionStylesDto, ComponentStylesDto } from './sites-styles.contracts';

export interface WebsiteDto {
  id: string;
  tenantId: string;
  name: string;
  slug: string;
  description?: string;
  templateId?: string;
  template?: TemplateDto;
  status: WebsiteStatus;
  publishedUrl?: string;
  customDomain?: string;
  customDomainStatus?: DomainStatus;
  customDomainVerificationToken?: string;
  sslStatus?: SslStatus;
  globalStyles?: GlobalStylesDto;
  seo: SeoSettingsDto;
  settings: WebsiteSettingsDto;
  pages: PageSummaryDto[];
  /** Number of pages; list endpoints return it without the pages themselves. */
  pagesCount?: number;
  stats: WebsiteStatsDto;
  createdAt: string;
  updatedAt: string;
  publishedAt?: string;
}

export type WebsiteStatus = 'draft' | 'published' | 'unpublished' | 'archived';
export type DomainStatus = 'pending' | 'verifying' | 'verified' | 'failed' | 'disconnected';
export type SslStatus = 'pending' | 'provisioning' | 'active' | 'failed';

export interface WebsiteSettingsDto {
  favicon?: MediaFileDto;
  defaultLanguage: string;
  languages: string[];
  enableAnalytics: boolean;
  analyticsId?: string;
  enableComments: boolean;
  passwordProtection?: PasswordProtectionDto;
  maintenanceMode: boolean;
  maintenanceMessage?: string;
}

export interface PasswordProtectionDto {
  enabled: boolean;
  password: string;
}

export interface SeoSettingsDto {
  defaultTitle: string;
  defaultDescription: string;
  defaultKeywords: string[];
  defaultOgImage?: MediaFileDto;
  twitterHandle?: string;
  structuredData?: Record<string, unknown>;
  robotsTxt?: string;
  customMetaTags: MetaTagDto[];
}

export interface WebsiteStatsDto {
  totalViews: number;
  uniqueVisitors: number;
  totalLeads: number;
  conversionRate: number;
  avgSessionDuration: number;
  topPages: PageStatDto[];
  viewsByDate: DateStatDto[];
  viewsByDevice: DeviceStatDto[];
  viewsByCountry: CountryStatDto[];
}

export interface PageStatDto {
  pageId: string;
  pageSlug: string;
  pageTitle: string;
  views: number;
  uniqueVisitors: number;
}

export interface DateStatDto {
  date: string;
  views: number;
  visitors: number;
}

export interface DeviceStatDto {
  device: 'desktop' | 'mobile' | 'tablet';
  views: number;
  percentage: number;
}

export interface CountryStatDto {
  countryCode: string;
  countryName: string;
  views: number;
}

export interface PageSummaryDto {
  id: string;
  title: string;
  slug: string;
  order: number;
  isHome: boolean;
  isPublished: boolean;
  sectionsCount: number;
  updatedAt: string;
}

export type WebsitesResponse = PaginatedResponse<WebsiteDto>;

export interface TemplateDto {
  id: string;
  name: string;
  displayName: string;
  description?: string;
  category: TemplateCategory;
  tags: string[];
  previewImageUrl: string;
  thumbnailUrl: string;
  isSystem: boolean;
  isActive: boolean;
  version: string;
  author?: string;
  pages: TemplatePageDto[];
  globalStyles: GlobalStylesDto;
  seoDefaults: SeoSettingsDto;
  requiredPlan?: string;
  createdAt: string;
  updatedAt: string;
}

export type TemplateCategory =
  | 'business'
  | 'portfolio'
  | 'restaurant'
  | 'medical'
  | 'services'
  | 'retail'
  | 'landing'
  | 'other';

export interface TemplatePageDto {
  id: string;
  title: string;
  slug: string;
  order: number;
  isHome: boolean;
  sections: TemplateSectionDto[];
  seo: SeoSettingsDto;
}

export interface TemplateSectionDto {
  id: string;
  type: SectionType;
  order: number;
  name?: string;
  props: Record<string, unknown>;
  styles: SectionStylesDto;
  components: TemplateComponentDto[];
}

export interface TemplateComponentDto {
  id: string;
  type: ComponentType;
  order: number;
  props: Record<string, unknown>;
  styles: ComponentStylesDto;
}

export type TemplatesResponse = PaginatedResponse<TemplateDto>;
