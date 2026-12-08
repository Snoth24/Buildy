/**
 * Mock Data - Core (Tenant, UserProfile) aligned with IdentityEndpoints.cs & docs/security/roles.md
 */

import { PERMISSIONS, TenantDto, UserProfileResponse } from '../models';

export const mockTenant: TenantDto = {
  id: '11111111-1111-1111-1111-111111111111',
  name: 'Mi Empresa Demo',
  slug: 'mi-empresa-demo',
  primaryColor: '#4F46E5',
  secondaryColor: '#06B6D4',
  plan: { id: 'plan-pro', name: 'pro', displayName: 'Pro' },
  settings: {
    timezone: 'America/Lima',
    language: 'es',
    dateFormat: 'DD/MM/YYYY',
    currency: 'USD'
  },
  createdAt: '2026-01-15T10:00:00Z'
};

export const mockUserProfile: UserProfileResponse = {
  id: '22222222-2222-2222-2222-222222222222',
  displayName: 'Juan Pérez',
  email: 'demo@buildy.app',
  tenantId: mockTenant.id,
  role: 'Owner'
};

export const ALL_SECTION_PERMISSIONS = Object.values(PERMISSIONS);
