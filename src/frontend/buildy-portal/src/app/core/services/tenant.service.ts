/**
 * Tenant Service - Manages active tenant context via Angular Signals
 */

import { Injectable, computed, signal } from '@angular/core';
import { TenantDto } from '../models';

@Injectable({ providedIn: 'root' })
export class TenantService {
  private readonly _currentTenant = signal<TenantDto | null>(null);
  private readonly _availableTenants = signal<TenantDto[]>([]);

  readonly currentTenant = this._currentTenant.asReadonly();
  readonly availableTenants = this._availableTenants.asReadonly();
  readonly tenantId = computed(() => this._currentTenant()?.id);
  readonly tenantSlug = computed(() => this._currentTenant()?.slug);
  readonly tenantName = computed(() => this._currentTenant()?.name);
  readonly tenantPlan = computed(() => this._currentTenant()?.plan);

  setCurrentTenant(tenant: TenantDto): void {
    this._currentTenant.set(tenant);
    this._availableTenants.update(list =>
      list.some(item => item.id === tenant.id)
        ? list.map(item => (item.id === tenant.id ? tenant : item))
        : [...list, tenant]
    );
  }

  switchTenant(tenantId: string): void {
    const found = this._availableTenants().find(t => t.id === tenantId);
    if (found) {
      this._currentTenant.set(found);
    }
  }

  updateTenantSettings(settings: Partial<TenantDto>): void {
    const current = this._currentTenant();
    if (current) {
      this._currentTenant.set({ ...current, ...settings });
    }
  }
}
