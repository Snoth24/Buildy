/**
 * User directory and support actions (SA-04, Agent B — docs/platform-admin/api-contracts.md).
 * Real API only. Reading a user's detail is audited by the API (platform.user.viewed).
 */

import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiClient } from '../../../core/http/api-client';
import { DirectoryPage, toParams } from '../tenants/platform-tenants-api.service';

export type UserStatus = 'Active' | 'Locked';

export interface PlatformUserListItem {
  id: string;
  displayName: string;
  maskedEmail: string;
  emailConfirmed: boolean;
  status: UserStatus;
  createdAt: string;
  activeMemberships: number;
}

export interface PlatformMembership {
  membershipId: string;
  tenantId: string;
  tenantName: string;
  tenantStatus: string;
  role: string;
  isActive: boolean;
  createdAt: string;
}

export interface PlatformUserDetail {
  id: string;
  displayName: string;
  email: string;
  emailConfirmed: boolean;
  status: UserStatus;
  createdAt: string;
  lockedAt: string | null;
  lockedOutUntil: string | null;
  sessionsRevokedAt: string | null;
  activeSessions: number;
  memberships: PlatformMembership[];
}

export interface UserSearch {
  search?: string;
  status?: 'active' | 'locked';
  sort?: 'createdAt' | 'displayName' | 'email';
  descending?: boolean;
  page?: number;
  pageSize?: number;
}

export type AccountAction = 'lock' | 'unlock' | 'sessions/revoke' | 'access-email';
export type MembershipAction = 'activate' | 'deactivate';

const BASE = '/platform/users';

@Injectable({ providedIn: 'root' })
export class PlatformUsersApiService extends ApiClient {
  search(query: UserSearch): Observable<DirectoryPage<PlatformUserListItem>> {
    return this.get(BASE, toParams(query));
  }

  getUser(id: string): Observable<PlatformUserDetail> {
    return this.get(`${BASE}/${encodeURIComponent(id)}`);
  }

  /** lock, unlock and sessions/revoke return the updated detail; access-email returns 204 (null). */
  account(id: string, action: AccountAction, reason: string): Observable<PlatformUserDetail | null> {
    return this.post(`${BASE}/${encodeURIComponent(id)}/${action}`, { reason });
  }

  membership(id: string, membershipId: string, action: MembershipAction, reason: string): Observable<PlatformUserDetail> {
    return this.post(`${BASE}/${encodeURIComponent(id)}/memberships/${encodeURIComponent(membershipId)}/${action}`, { reason });
  }
}
