/**
 * AI API Contracts (Section 3.10)
 */

import { SectionType } from './sites-page.contracts';

export interface AiSiteDraftRequest {
  businessDescription: string;
  language?: string;
  tone?: string;
}

export interface AiSeoProposal {
  title?: string;
  description?: string;
  keywords?: string[];
}

export interface AiPaletteProposal {
  primary: string;
  secondary: string;
  accent: string;
  background: string;
  text: string;
}

export interface AiSectionProposal {
  type: SectionType;
  title?: string;
  body?: string;
  props?: Record<string, string>;
}

export interface AiPageProposal {
  slug: string;
  title: string;
  sections: AiSectionProposal[];
  seo?: AiSeoProposal;
}

export interface AiSiteDraftProposal {
  businessName: string;
  businessType: string;
  pages: AiPageProposal[];
  seo: AiSeoProposal;
  palette: AiPaletteProposal;
  designNotes?: string;
}

export interface CreateSiteFromAiProposalRequest {
  proposal: AiSiteDraftProposal;
  siteName: string;
  slug: string;
}

/** GET /api/ai/usage (backend AiUsageSummary). */
export interface AiUsageDto {
  current: number;
  maximum: number;
  remaining: number;
  resetsAt: string;
}
