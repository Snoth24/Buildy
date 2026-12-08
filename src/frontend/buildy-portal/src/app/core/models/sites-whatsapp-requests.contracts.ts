/**
 * Sites API Contracts - WhatsApp, Domains & Requests
 */

import { FormFieldDto, FormSettingsDto, UtmDataDto } from './sites-forms.contracts';
import { LeadSource, MediaFileDto } from './sites-media-leads.contracts';
import { ComponentType, PageSeoDto, SectionType } from './sites-page.contracts';
import { ComponentStylesDto, SectionStylesDto } from './sites-styles.contracts';
import { SeoSettingsDto, WebsiteSettingsDto } from './sites-website.contracts';

export interface WhatsAppConfigDto {
  id: string;
  websiteId: string;
  phoneNumber: string;
  defaultMessage?: string;
  buttonText: string;
  buttonIcon?: string;
  position: 'bottom-right' | 'bottom-left' | 'floating';
  showOnMobile: boolean;
  showOnDesktop: boolean;
  prefillMessage: boolean;
  trackClicks: boolean;
  isActive: boolean;
  createdAt: string;
  updatedAt: string;
}

export interface CreateWebsiteRequest {
  name: string;
  slug: string;
  description?: string;
  templateId?: string;
}

export interface UpdateWebsiteRequest {
  name?: string;
  slug?: string;
  description?: string;
  settings?: Partial<WebsiteSettingsDto>;
  seo?: Partial<SeoSettingsDto>;
}

export interface PublishWebsiteRequest {
  customDomain?: string;
}

export interface ConnectDomainRequest {
  customDomain: string;
}

export interface DomainVerificationResultDto {
  customDomain: string;
  status: 'pending' | 'verifying' | 'verified' | 'failed';
  sslStatus: 'none' | 'pending' | 'provisioning' | 'active' | 'failed';
  verificationRecord: {
    type: 'TXT' | 'CNAME';
    name: string;
    value: string;
  };
  /** CNAME the customer creates so the domain reaches the platform (API Tarea 11). */
  routingRecord?: {
    type: 'CNAME';
    name: string;
    value: string;
  };
  verifiedAt?: string;
}

export interface CloneWebsiteRequest {
  name: string;
  slug: string;
}

export interface CreatePageRequest {
  title: string;
  slug: string;
  description?: string;
  isHome?: boolean;
  templateId?: string;
}

export interface UpdatePageRequest {
  title?: string;
  slug?: string;
  description?: string;
  isHome?: boolean;
  seo?: Partial<PageSeoDto>;
  isPublished?: boolean;
}

export interface ReorderSectionsRequest {
  sectionIds: string[];
}

export interface ReorderComponentsRequest {
  componentIds: string[];
}

export interface CreateSectionRequest {
  type: SectionType;
  name?: string;
  props?: Record<string, unknown>;
  styles?: SectionStylesDto;
  order?: number;
}

export interface UpdateSectionRequest {
  name?: string;
  props?: Record<string, unknown>;
  styles?: SectionStylesDto;
  isVisible?: boolean;
  order?: number;
}

export interface CreateComponentRequest {
  type: ComponentType;
  name?: string;
  props?: Record<string, unknown>;
  styles?: ComponentStylesDto;
  order?: number;
}

export interface UpdateComponentRequest {
  name?: string;
  props?: Record<string, unknown>;
  styles?: ComponentStylesDto;
  isVisible?: boolean;
  order?: number;
}

export interface UploadMediaRequest {
  file: File;
  websiteId?: string;
  folder?: string;
  tags?: string[];
  alt?: string;
  isPublic?: boolean;
}

export interface UploadMediaResponse {
  mediaFile: MediaFileDto;
  uploadUrl?: string;
}

export interface CreateFormRequest {
  name: string;
  fields: Omit<FormFieldDto, 'id'>[];
  settings: FormSettingsDto;
}

export interface UpdateFormRequest {
  name?: string;
  fields?: Omit<FormFieldDto, 'id'>[];
  settings?: Partial<FormSettingsDto>;
}

export interface CreateLeadRequest {
  websiteId: string;
  pageId?: string;
  formId?: string;
  data: Record<string, unknown>;
  source: LeadSource;
  utmData?: UtmDataDto;
  referrer?: string;
  userAgent?: string;
}

export interface UpdateWhatsAppConfigRequest {
  phoneNumber?: string;
  defaultMessage?: string;
  buttonText?: string;
  buttonIcon?: string;
  position?: 'bottom-right' | 'bottom-left' | 'floating';
  showOnMobile?: boolean;
  showOnDesktop?: boolean;
  prefillMessage?: boolean;
  trackClicks?: boolean;
  isActive?: boolean;
}
