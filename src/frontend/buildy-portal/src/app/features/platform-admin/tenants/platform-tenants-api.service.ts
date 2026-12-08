/**
 * Tenant directory (SA-03, Agent B — docs/platform-admin/api-contracts.md). Real API only.
 */

import { HttpParams } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiClient } from '../../../core/http/api-client';

export type TenantStatus = 'Active' | 'Suspended';

export interface DirectoryPage<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalItems: number;
  totalPages: number;
}

export interface PlatformTenantListItem {
  id: string;
  name: string;
  status: TenantStatus;
  createdAt: string;
  activeMembers: number;
  maskedOwnerEmail: string | null;
}

export interface PlatformTenantOwner { userId: string; displayName: string; email: string; }

export interface PlatformTenantSubscription { planCode: string; planName: string; status: string; currentPeriodEndUtc: string; }

export interface PlatformTenantDetail {
  id: string;
  name: string;
  status: TenantStatus;
  createdAt: string;
  statusChangedAt: string | null;
  statusReason: string | null;
  owners: PlatformTenantOwner[];
  activeMembers: number;
  inactiveMembers: number;
  subscriptionAvailable: boolean;
  subscription: PlatformTenantSubscription | null;
}

export interface TenantSearch {
  search?: string;
  status?: 'active' | 'suspended';
  sort?: 'createdAt' | 'name' | 'status';
  descending?: boolean;
  page?: number;
  pageSize?: number;
}

const BASE = '/platform/tenants';

@Injectable({ providedIn: 'root' })
export class PlatformTenantsApiService extends ApiClient {
  search(query: TenantSearch): Observable<DirectoryPage<PlatformTenantListItem>> {
    return this.get(BASE, toParams(query));
  }

  getTenant(id: string): Observable<PlatformTenantDetail> {
    return this.get(`${BASE}/${encodeURIComponent(id)}`);
  }

  suspend(id: string, reason: string): Observable<PlatformTenantDetail> {
    return this.post(`${BASE}/${encodeURIComponent(id)}/suspend`, { reason });
  }

  reactivate(id: string, reason: string): Observable<PlatformTenantDetail> {
    return this.post(`${BASE}/${encodeURIComponent(id)}/reactivate`, { reason });
  }
}

export function toParams(query: object): HttpParams {
  let params = new HttpParams();
  for (const [key, value] of Object.entries(query)) {
    if (value !== undefined && value !== null && value !== '') params = params.set(key, String(value));
  }
  return params;
}
