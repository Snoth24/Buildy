/**
 * Platform billing administration API (SA-06). Always the real API: these routes have no mock,
 * and the API authorizes every call with a platform permission (the portal only hides UI).
 */

import { HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiClient } from '../../../core/http/api-client';
import {
  AdminPage,
  AdminPaymentActionResult,
  AdminPaymentRow,
  AdminPlanChangeResult,
  AdminSubscriptionRow,
  AdminSubscriptionSummary,
  AdminTenantBilling,
  PaymentFilters,
  SubscriptionFilters
} from './platform-billing.models';

const BASE = '/platform-admin/billing';

@Injectable({ providedIn: 'root' })
export class PlatformBillingApiService extends ApiClient {
  searchSubscriptions(filters: SubscriptionFilters): Observable<AdminPage<AdminSubscriptionRow>> {
    return this.get(`${BASE}/subscriptions`, toParams(filters));
  }

  searchPayments(filters: PaymentFilters): Observable<AdminPage<AdminPaymentRow>> {
    return this.get(`${BASE}/payments`, toParams(filters));
  }

  getTenant(tenantId: string): Observable<AdminTenantBilling> {
    return this.get(`${BASE}/tenants/${encodeURIComponent(tenantId)}`);
  }

  confirmPayment(tenantId: string, reference: string, reason: string): Observable<AdminPaymentActionResult> {
    return this.post(`${BASE}/tenants/${encodeURIComponent(tenantId)}/payments/${encodeURIComponent(reference)}/confirm`, { reason });
  }

  rejectPayment(tenantId: string, reference: string, reason: string): Observable<AdminPaymentActionResult> {
    return this.post(`${BASE}/tenants/${encodeURIComponent(tenantId)}/payments/${encodeURIComponent(reference)}/reject`, { reason });
  }

  requestPlanChange(tenantId: string, planCode: string, reason: string): Observable<AdminPlanChangeResult> {
    return this.post(`${BASE}/tenants/${encodeURIComponent(tenantId)}/plan-change`, { planCode, reason });
  }

  cancelAtPeriodEnd(tenantId: string, reason: string): Observable<AdminSubscriptionSummary> {
    return this.post(`${BASE}/tenants/${encodeURIComponent(tenantId)}/cancel-at-period-end`, { reason });
  }
}

function toParams(filters: object): HttpParams {
  let params = new HttpParams();
  for (const [key, value] of Object.entries(filters)) {
    if (value !== undefined && value !== null && value !== '') params = params.set(key, String(value));
  }
  return params;
}

const ERROR_MESSAGES: Record<string, string> = {
  'billing.admin.reason_required': 'Indica un motivo de 5 a 500 caracteres.',
  'billing.plan_not_found': 'El plan no existe.',
  'billing.payment_not_found': 'No existe esa solicitud de pago para el tenant indicado.',
  'billing.admin.subscription_not_found': 'El tenant no tiene suscripción: está en Free hasta que use Billing.',
  'billing.payment_not_pending': 'La solicitud ya no está pendiente o venció.',
  'billing.payment_already_pending': 'El tenant ya tiene un pago pendiente. Confírmalo o recházalo primero.',
  'billing.subscription_not_renewable': 'La suscripción no admite esta operación.',
  'billing.admin.payment_cancelled': 'La solicitud fue cancelada o rechazada y no se puede confirmar.',
  'billing.admin.payment_already_confirmed': 'La solicitud ya fue confirmada y no se puede rechazar.'
};

/**
 * Message for a failed call. 401/403 never echo server details (no tenant data leaks);
 * known Billing errors are translated; anything else is generic.
 */
export function platformBillingError(error: unknown): string {
  if (!(error instanceof HttpErrorResponse)) return 'No se pudo completar la operación.';
  if (error.status === 401) return 'Tu sesión expiró. Vuelve a iniciar sesión.';
  if (error.status === 403) return 'No tienes un permiso de plataforma para esta acción.';
  if (error.status === 0) return 'No se pudo conectar con el API.';
  const code = (error.error as { title?: string } | null)?.title;
  return (code && ERROR_MESSAGES[code]) || 'No se pudo completar la operación.';
}
