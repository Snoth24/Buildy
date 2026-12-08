/**
 * Platform usage dashboard (SA-07) — DTOs of /api/platform-admin/usage.
 * Every figure comes from Billing's persisted data; there are no revenue figures.
 */

export type QuotaState = 'Ok' | 'Near' | 'AtLimit' | 'Over';

export type PlanLimit =
  | 'Websites'
  | 'PagesPerWebsite'
  | 'StorageMb'
  | 'CustomDomains'
  | 'AiGenerationsPerMonth'
  | 'LeadsPerMonth'
  | 'ObjectsPerWebsite';

export interface PlanTenantCount { planCode: string; planName: string; tenants: number; }
export interface SubscriptionStatusCount { status: string; subscriptions: number; }
export interface QuotaTotal { limit: PlanLimit; total: number; monthly: boolean; }

export interface PlatformUsageOverview {
  generatedAtUtc: string;
  monthStartUtc: string;
  tenantsWithSubscription: number;
  tenantsByPlan: PlanTenantCount[];
  subscriptionsByStatus: SubscriptionStatusCount[];
  pendingPayments: number;
  totals: QuotaTotal[];
  tenantsWithUsage: number;
  tenantsNearLimit: number;
  tenantsAtLimit: number;
  tenantsOverLimit: number;
}

export interface QuotaUsage { limit: PlanLimit; used: number; max: number | null; percent: number; state: QuotaState; }

export interface TenantUsageRow {
  tenantId: string;
  planCode: string;
  worstState: QuotaState;
  worstPercent: number;
  quotas: QuotaUsage[];
}

export interface UsagePage<T> { items: T[]; page: number; pageSize: number; total: number; }

export interface TenantUsageFilters {
  tenantId?: string;
  planCode?: string;
  minState?: QuotaState;
  limit?: PlanLimit;
  page?: number;
  pageSize?: number;
}

/** Same threshold as the API (QuotaThresholds.NearPercent). */
export const NEAR_PERCENT = 80;

export const LIMIT_LABELS: Record<PlanLimit, string> = {
  Websites: 'Sitios web',
  PagesPerWebsite: 'Páginas por sitio',
  StorageMb: 'Almacenamiento (MB)',
  CustomDomains: 'Dominios propios',
  AiGenerationsPerMonth: 'Generaciones IA / mes',
  LeadsPerMonth: 'Leads / mes',
  ObjectsPerWebsite: 'Objetos por sitio'
};

export const LIMITS = Object.keys(LIMIT_LABELS) as PlanLimit[];

export function quotaStateLabel(state: QuotaState): { label: string; severity: 'success' | 'warn' | 'danger' | 'secondary' } {
  switch (state) {
    case 'Over': return { label: 'Excedido', severity: 'danger' };
    case 'AtLimit': return { label: 'En el límite', severity: 'danger' };
    case 'Near': return { label: `Cerca (≥ ${NEAR_PERCENT} %)`, severity: 'warn' };
    default: return { label: 'Normal', severity: 'success' };
  }
}

/** "3 / 5", "7 / sin límite". */
export function quotaText(q: QuotaUsage): string {
  return `${q.used} / ${q.max === null ? 'sin límite' : q.max}`;
}

/** Width of the bar, 0-100 (an exceeded quota fills it). */
export function barWidth(q: QuotaUsage): number {
  if (q.max === null) return 0;
  if (q.max === 0) return q.used > 0 ? 100 : 0;
  return Math.min(100, Math.round((q.used * 100) / q.max));
}
