/**
 * Platform usage dashboard API (SA-07). Always the real API (no mock); the API authorizes
 * every call with platform.usage.read.
 *
 * Tenant and user counts are not in Billing: they come from the directories (SA-03/SA-04,
 * GET /api/platform/tenants|users → totalItems). When a route is not available or not
 * allowed, the page shows "Dato no disponible" instead of a guess.
 */

import { HttpContext, HttpParams } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { Observable, catchError, map, of } from 'rxjs';
import { ApiClient } from '../../../core/http/api-client';
import { SKIP_AUTH_REFRESH_REDIRECT } from '../../../core/interceptors/error.interceptor';
import { PlatformUsageOverview, TenantUsageFilters, TenantUsageRow, UsagePage } from './platform-usage.models';

const BASE = '/platform-admin/usage';

@Injectable({ providedIn: 'root' })
export class PlatformUsageApiService extends ApiClient {
  getOverview(): Observable<PlatformUsageOverview> {
    return this.get(`${BASE}/overview`);
  }

  searchTenants(filters: TenantUsageFilters): Observable<UsagePage<TenantUsageRow>> {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(filters)) {
      if (value !== undefined && value !== null && value !== '') params = params.set(key, String(value));
    }
    return this.get(`${BASE}/tenants`, params);
  }

  /** Total tenants from the tenant directory (SA-03, platform.tenants.read); null when unavailable. */
  countTenants(): Observable<number | null> {
    return this.countFrom('/platform/tenants');
  }

  /** Total users from the user directory (SA-04, platform.users.read); null when unavailable. */
  countUsers(): Observable<number | null> {
    return this.countFrom('/platform/users');
  }

  /**
   * totalItems of a directory list, asking for one row only. Optional figure: its failure
   * (route not deployed yet, permission missing) must not raise an error toast.
   */
  private countFrom(path: string): Observable<number | null> {
    return this.http.get<{ totalItems?: number }>(`${this.baseUrl}${path}`, {
      params: new HttpParams().set('pageSize', 1),
      context: new HttpContext().set(SKIP_AUTH_REFRESH_REDIRECT, true)
    }).pipe(
      map(result => (typeof result?.totalItems === 'number' ? result.totalItems : null)),
      catchError(() => of(null))
    );
  }
}
