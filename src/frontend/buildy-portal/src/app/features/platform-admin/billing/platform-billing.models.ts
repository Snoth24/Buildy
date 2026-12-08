/**
 * Contracts of /api/platform-admin/billing (SA-06). Same shapes as the API
 * (docs/platform-admin/billing.md); enums are serialized as strings.
 */

export type SubscriptionStatus = 'Active' | 'PastDue' | 'Cancelled';
export type PaymentStatus = 'Pending' | 'Confirmed' | 'Cancelled';
export type PaymentPurpose = 'PlanChange' | 'Renewal';

export interface AdminPage<T> {
  items: T[];
  page: number;
  pageSize: number;
  total: number;
}

export interface AdminSubscriptionRow {
  subscriptionId: string;
  tenantId: string;
  planCode: string;
  planName: string;
  status: SubscriptionStatus;
  currentPeriodStart: string;
  currentPeriodEnd: string;
  cancelAtPeriodEnd: boolean;
  pendingPlanCode: string | null;
  pendingPaymentReference: string | null;
  updatedAt: string;
}

export interface AdminPaymentRow {
  paymentId: string;
  tenantId: string;
  subscriptionId: string;
  providerReference: string;
  purpose: PaymentPurpose;
  status: PaymentStatus;
  isExpired: boolean;
  planCode: string;
  amountMinorUnits: number;
  currency: string;
  createdAt: string;
  dueAt: string;
  confirmedAt: string | null;
}

export interface AdminTenantBilling {
  tenantId: string;
  subscription: AdminSubscriptionRow | null;
  effectivePlanCode: string;
  limits: Record<string, number>;
  recentPayments: AdminPaymentRow[];
}

/** Tenant-facing subscription summary returned by the actions. */
export interface AdminSubscriptionSummary {
  id: string;
  planCode: string;
  status: SubscriptionStatus;
  currentPeriodStart: string;
  currentPeriodEnd: string;
  cancelAtPeriodEnd: boolean;
  pendingPlanCode: string | null;
  pendingPaymentReference: string | null;
}

export interface AdminPaymentActionResult {
  payment: AdminPaymentRow;
  subscription: AdminSubscriptionSummary;
  /** False when the payment already had the requested state (idempotent repeat). */
  changed: boolean;
}

export interface AdminPlanChangeResult {
  subscription: AdminSubscriptionSummary;
  payment: { providerReference: string; status: PaymentStatus; amountMinorUnits: number; currency: string; dueAt: string } | null;
}

export interface SubscriptionFilters {
  tenantId?: string;
  planCode?: string;
  status?: SubscriptionStatus;
  hasPendingPayment?: boolean;
  page?: number;
  pageSize?: number;
}

export interface PaymentFilters {
  status?: PaymentStatus;
  tenantId?: string;
  reference?: string;
  page?: number;
  pageSize?: number;
}

/** Reason rules shared with the API (BillingAdminActor). */
export const REASON_MIN = 5;
export const REASON_MAX = 500;

/** Display state of a payment request: the stored status, with Pending split by due date. */
export function paymentState(row: Pick<AdminPaymentRow, 'status' | 'isExpired'>): { label: string; severity: 'warn' | 'success' | 'danger' | 'secondary' } {
  if (row.status === 'Confirmed') return { label: 'Confirmado', severity: 'success' };
  if (row.status === 'Cancelled') return { label: 'Cancelado / rechazado', severity: 'danger' };
  return row.isExpired ? { label: 'Pendiente vencido', severity: 'secondary' } : { label: 'Pendiente', severity: 'warn' };
}

export function formatAmount(minorUnits: number, currency: string): string {
  return `${(minorUnits / 100).toFixed(2)} ${currency}`;
}
