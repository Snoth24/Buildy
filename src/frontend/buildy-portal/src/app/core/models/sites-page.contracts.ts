/**
 * Sites API Contracts - Page, Section, Component (Section 3.10 SectionTypes)
 */

import { PaginatedResponse } from './common.types';
import { MediaFileDto } from './sites-media-leads.contracts';
import { SectionStylesDto, ComponentStylesDto } from './sites-styles.contracts';

export const CANONICAL_SECTION_TYPES = [
  'hero',
  'about',
  'services',
  'gallery',
  'testimonials',
  'contact',
  'form',
  'cta',
  'whatsapp',
  'text',
  'image',
  'footer',
  /** Free-form canvas of positioned objects (Stencils). */
  'canvas'
] as const;

export type SectionType = (typeof CANONICAL_SECTION_TYPES)[number];

export interface PageDto {
  id: string;
  websiteId: string;
  title: string;
  slug: string;
  description?: string;
  order: number;
  isHome: boolean;
  isPublished: boolean;
  seo: PageSeoDto;
  sections: SectionDto[];
  createdAt: string;
  updatedAt: string;
  publishedAt?: string;
}

export interface PageSeoDto {
  title: string;
  description: string;
  keywords: string[];
  noIndex?: boolean;
  ogTitle?: string;
  ogDescription?: string;
  ogImage?: MediaFileDto;
  /** Social preview image saved by the API (https URL or site path). */
  ogImageUrl?: string;
  ogType?: string;
  twitterCard?: string;
  twitterTitle?: string;
  twitterDescription?: string;
  twitterImage?: MediaFileDto;
  canonicalUrl?: string;
  robots?: string;
  structuredData?: Record<string, unknown>;
  customMetaTags: MetaTagDto[];
}

export interface MetaTagDto {
  name: string;
  content: string;
  property?: string;
}

export type PagesResponse = PaginatedResponse<PageDto>;

export interface SectionDto {
  id: string;
  pageId: string;
  type: SectionType;
  order: number;
  name?: string;
  props: Record<string, unknown>;
  styles: SectionStylesDto;
  components: ComponentDto[];
  isVisible: boolean;
  createdAt: string;
  updatedAt: string;
}

export type SectionsResponse = PaginatedResponse<SectionDto>;

export interface ComponentDto {
  id: string;
  sectionId: string;
  type: ComponentType;
  order: number;
  name?: string;
  props: Record<string, unknown>;
  styles: ComponentStylesDto;
  isVisible: boolean;
  createdAt: string;
  updatedAt: string;
}

export type ComponentType =
  | 'heading'
  | 'text'
  | 'button'
  | 'image'
  | 'video'
  | 'icon'
  | 'divider'
  | 'spacer'
  | 'container'
  | 'grid'
  | 'flex'
  | 'card'
  | 'badge'
  | 'avatar'
  | 'form'
  | 'input'
  | 'textarea'
  | 'select'
  | 'checkbox'
  | 'radio'
  | 'switch'
  | 'file-upload'
  | 'whatsapp-button'
  | 'social-links'
  | 'map'
  | 'accordion'
  | 'tabs'
  | 'carousel'
  | 'counter'
  | 'list'
  | 'custom';

export type ComponentsResponse = PaginatedResponse<ComponentDto>;
