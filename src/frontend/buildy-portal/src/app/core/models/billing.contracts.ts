/**
 * Billing API Contracts
 */

import { PaginatedResponse } from './common.types';

export interface PlanDto {
  id: string;
  name: string;
  displayName: string;
  description?: string;
  priceMonthly: number;
  priceYearly: number;
  currency: string;
  features: PlanFeatureDto[];
  limits: PlanLimitsDto;
  isPopular: boolean;
  isActive: boolean;
}

export interface PlanFeatureDto {
  id: string;
  name: string;
  displayName: string;
  description?: string;
  isIncluded: boolean;
  limit?: number;
}

export interface PlanLimitsDto {
  websites: number;
  pagesPerWebsite: number;
  storageMb: number;
  aiCreditsPerMonth: number;
  customDomains: number;
  teamMembers: number;
  leadsPerMonth: number;
  formSubmissionsPerMonth: number;
  /** Canvas objects (Stencils) per website; undefined when the plan does not limit them. */
  objectsPerWebsite?: number;
}

export interface SubscriptionDto {
  id: string;
  tenantId: string;
  planId: string;
  plan: PlanDto;
  status: SubscriptionStatus;
  billingCycle: BillingCycle;
  currentPeriodStart: string;
  currentPeriodEnd: string;
  cancelAtPeriodEnd: boolean;
  canceledAt?: string;
  paymentMethod?: PaymentMethodDto;
  createdAt: string;
  updatedAt?: string;
}

export type SubscriptionStatus = 'trialing' | 'active' | 'past_due' | 'canceled' | 'incomplete' | 'incomplete_expired' | 'paused';
export type BillingCycle = 'monthly' | 'yearly';

export interface PaymentMethodDto {
  id: string;
  type: 'card' | 'bank_transfer' | 'wallet';
  brand?: string;
  last4?: string;
  expiryMonth?: number;
  expiryYear?: number;
  isDefault: boolean;
}

export interface InvoiceDto {
  id: string;
  subscriptionId: string;
  number: string;
  status: InvoiceStatus;
  amount: number;
  currency: string;
  subtotal: number;
  tax: number;
  total: number;
  periodStart: string;
  periodEnd: string;
  dueDate: string;
  paidAt?: string;
  pdfUrl?: string;
  items: InvoiceItemDto[];
  createdAt: string;
}

export type InvoiceStatus = 'draft' | 'open' | 'paid' | 'void' | 'uncollectible';

export interface InvoiceItemDto {
  description: string;
  quantity: number;
  unitPrice: number;
  amount: number;
}

export interface ChangePlanRequest {
  planId: string;
  billingCycle?: BillingCycle;
  prorationBehavior?: 'create_prorations' | 'none' | 'always_invoice';
}

export interface CheckoutSessionRequest {
  planId: string;
  billingCycle: BillingCycle;
  successUrl: string;
  cancelUrl: string;
}

export interface CheckoutSessionResponse {
  sessionId: string;
  url: string;
}

export interface InvoicesResponse extends PaginatedResponse<InvoiceDto> {}