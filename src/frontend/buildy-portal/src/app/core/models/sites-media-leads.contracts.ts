/**
 * Sites API Contracts - Media, Leads
 */

import { PaginatedResponse } from './common.types';

// ============================================================================
// MEDIA
// ============================================================================

export interface MediaFileDto {
  id: string;
  tenantId: string;
  websiteId?: string;
  fileName: string;
  originalName: string;
  mimeType: string;
  size: number;
  width?: number;
  height?: number;
  url: string;
  thumbnailUrl?: string;
  folder?: string;
  tags: string[];
  alt?: string;
  isPublic: boolean;
  uploadedBy: string;
  createdAt: string;
}

export interface MediaFilesResponse extends PaginatedResponse<MediaFileDto> {}

// ============================================================================
// LEADS
// ============================================================================

export interface LeadDto {
  id: string;
  websiteId: string;
  pageId?: string;
  formId?: string;
  data: Record<string, unknown>;
  source: LeadSource;
  status: LeadStatus;
  notes?: string;
  assignedTo?: string;
  utmSource?: string;
  utmMedium?: string;
  utmCampaign?: string;
  utmContent?: string;
  utmTerm?: string;
  referrer?: string;
  userAgent?: string;
  ipAddress?: string;
  country?: string;
  createdAt: string;
  updatedAt: string;
}

export type LeadSource = 'form' | 'whatsapp' | 'phone' | 'email' | 'chat' | 'import' | 'manual' | 'api';
export type LeadStatus = 'new' | 'contacted' | 'qualified' | 'unqualified' | 'converted' | 'archived';

export interface LeadsResponse extends PaginatedResponse<LeadDto> {}