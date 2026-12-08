/**
 * Auth & Identity API Contracts
 * Aligned 1:1 with docs/api/auth-flow.md, docs/security/roles.md, and IdentityEndpoints.cs
 */

export const PERMISSIONS = {
  SITES_READ: 'sites.read',
  SITES_WRITE: 'sites.write',
  SITES_PUBLISH: 'sites.publish',
  SITES_DELETE: 'sites.delete',
  LEADS_READ: 'leads.read',
  MEDIA_MANAGE: 'media.manage',
  DOMAINS_MANAGE: 'domains.manage',
  AI_USE: 'ai.use',
  BILLING_MANAGE: 'billing.manage',
  USERS_MANAGE: 'users.manage'
} as const;

export type PermissionKey = (typeof PERMISSIONS)[keyof typeof PERMISSIONS];

export type RoleName = 'Owner' | 'Admin' | 'Editor' | 'Viewer';

export const ROLE_DEFAULT_PERMISSIONS: Record<RoleName, PermissionKey[]> = {
  Owner: [
    PERMISSIONS.SITES_READ,
    PERMISSIONS.SITES_WRITE,
    PERMISSIONS.SITES_PUBLISH,
    PERMISSIONS.SITES_DELETE,
    PERMISSIONS.LEADS_READ,
    PERMISSIONS.MEDIA_MANAGE,
    PERMISSIONS.DOMAINS_MANAGE,
    PERMISSIONS.AI_USE,
    PERMISSIONS.BILLING_MANAGE,
    PERMISSIONS.USERS_MANAGE
  ],
  Admin: [
    PERMISSIONS.SITES_READ,
    PERMISSIONS.SITES_WRITE,
    PERMISSIONS.SITES_PUBLISH,
    PERMISSIONS.SITES_DELETE,
    PERMISSIONS.LEADS_READ,
    PERMISSIONS.MEDIA_MANAGE,
    PERMISSIONS.DOMAINS_MANAGE,
    PERMISSIONS.AI_USE,
    PERMISSIONS.USERS_MANAGE
  ],
  Editor: [
    PERMISSIONS.SITES_READ,
    PERMISSIONS.SITES_WRITE,
    PERMISSIONS.SITES_PUBLISH,
    PERMISSIONS.LEADS_READ,
    PERMISSIONS.MEDIA_MANAGE,
    PERMISSIONS.AI_USE
  ],
  Viewer: [PERMISSIONS.SITES_READ, PERMISSIONS.LEADS_READ]
};

export interface RegisterRequest {
  tenantName: string;
  displayName: string;
  email: string;
  password: string;
}

export interface LoginRequest {
  email: string;
  password: string;
  tenantId?: string;
}

export interface ForgotPasswordRequest {
  email: string;
}

export interface ResetPasswordRequest {
  email: string;
  token: string;
  newPassword: string;
}

export interface UpdateProfileRequest {
  displayName: string;
}

export interface ChangeRoleRequest {
  role: RoleName;
}

export interface UserProfileResponse {
  id: string;
  displayName: string;
  email: string;
  tenantId: string;
  role: RoleName;
}

export interface AuthenticationResponse {
  accessToken: string;
  accessTokenExpiresAt: string;
  user: UserProfileResponse;
}

export interface TenantDto {
  id: string;
  name: string;
  slug: string;
  logoUrl?: string;
  primaryColor?: string;
  secondaryColor?: string;
  plan: PlanSummaryDto;
  settings: TenantSettingsDto;
  createdAt: string;
}

export interface PlanSummaryDto {
  id: string;
  name: string;
  displayName: string;
}

export interface TenantSettingsDto {
  timezone: string;
  language: string;
  dateFormat: string;
  currency: string;
}
