/**
 * Dashboard API Contracts
 */

import { SubscriptionStatus } from './billing.contracts';
import { PlanLimitsDto } from './billing.contracts';

// ============================================================================
// DASHBOARD STATS
// ============================================================================

export interface DashboardStatsDto {
  websites: WebsiteStatsSummaryDto;
  leads: LeadsStatsDto;
  subscription: SubscriptionSummaryDto;
  aiUsage: AiUsageStatsDto;
  storage: StorageStatsDto;
  recentActivity: ActivityItemDto[];
}

export interface WebsiteStatsSummaryDto {
  total: number;
  published: number;
  draft: number;
  totalViews: number;
  totalLeads: number;
  conversionRate: number;
}

export interface LeadsStatsDto {
  total: number;
  new: number;
  contacted: number;
  converted: number;
  thisMonth: number;
  lastMonth: number;
  growth: number;
}

export interface SubscriptionSummaryDto {
  planName: string;
  planDisplayName: string;
  status: SubscriptionStatus;
  currentPeriodEnd: string;
  limits: PlanLimitsDto;
  usage: PlanUsageDto;
}

export interface PlanUsageDto {
  websites: { current: number; limit: number; percentage: number };
  storage: { current: number; limit: number; percentage: number };
  aiCredits: { current: number; limit: number; percentage: number };
  leads: { current: number; limit: number; percentage: number };
  teamMembers: { current: number; limit: number; percentage: number };
}

export interface AiUsageStatsDto {
  creditsUsed: number;
  creditsLimit: number;
  requestsCount: number;
  byFeature: Record<string, number>;
}

export interface StorageStatsDto {
  usedMb: number;
  limitMb: number;
  percentage: number;
  byType: Record<string, number>;
}

export interface ActivityItemDto {
  id: string;
  type: ActivityType;
  title: string;
  description?: string;
  entityType: string;
  entityId: string;
  userId: string;
  userName: string;
  metadata?: Record<string, unknown>;
  createdAt: string;
}

export type ActivityType =
  | 'website_created'
  | 'website_published'
  | 'website_unpublished'
  | 'website_updated'
  | 'template_cloned'
  | 'lead_captured'
  | 'form_submitted'
  | 'subscription_changed'
  | 'plan_upgraded'
  | 'plan_downgraded'
  | 'payment_succeeded'
  | 'payment_failed'
  | 'user_invited'
  | 'user_joined'
  | 'settings_changed'
  | 'ai_generated'
  | 'media_uploaded'
  | 'domain_connected'
  | 'domain_verified';