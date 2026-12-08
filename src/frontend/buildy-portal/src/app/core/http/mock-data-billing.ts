/**
 * Mock Data - Subscription & Invoices
 */

import { SubscriptionDto, InvoiceDto } from '../models';
import { mockPlans } from './mock-data-plans';

export const mockSubscription: SubscriptionDto = {
  id: 'sub-1', tenantId: 'tenant-1', planId: 'plan-pro', plan: mockPlans[1],
  status: 'active', billingCycle: 'monthly',
  currentPeriodStart: '2024-12-01T00:00:00Z', currentPeriodEnd: '2025-01-01T00:00:00Z',
  cancelAtPeriodEnd: false,
  paymentMethod: { id: 'pm-1', type: 'card', brand: 'Visa', last4: '4242', expiryMonth: 12, expiryYear: 2026, isDefault: true },
  createdAt: '2024-01-15T10:00:00Z', updatedAt: '2024-12-01T00:00:00Z'
};

export const mockInvoices: InvoiceDto[] = [
  { id: 'inv-1', subscriptionId: 'sub-1', number: 'INV-2024-001', status: 'paid', amount: 299, currency: 'MXN', subtotal: 257.76, tax: 41.24, total: 299, periodStart: '2024-11-01T00:00:00Z', periodEnd: '2024-12-01T00:00:00Z', dueDate: '2024-11-01T00:00:00Z', paidAt: '2024-11-01T10:30:00Z', pdfUrl: '/invoices/INV-2024-001.pdf', items: [{ description: 'Plan Pro - Mensual', quantity: 1, unitPrice: 257.76, amount: 257.76 }], createdAt: '2024-11-01T00:00:00Z' },
  { id: 'inv-2', subscriptionId: 'sub-1', number: 'INV-2024-002', status: 'paid', amount: 299, currency: 'MXN', subtotal: 257.76, tax: 41.24, total: 299, periodStart: '2024-10-01T00:00:00Z', periodEnd: '2024-11-01T00:00:00Z', dueDate: '2024-10-01T00:00:00Z', paidAt: '2024-10-01T09:15:00Z', pdfUrl: '/invoices/INV-2024-002.pdf', items: [{ description: 'Plan Pro - Mensual', quantity: 1, unitPrice: 257.76, amount: 257.76 }], createdAt: '2024-10-01T00:00:00Z' }
];