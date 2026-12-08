using Microsoft.AspNetCore.Authorization;

namespace Buildy.Api.Endpoints.PlatformAdmin;

/// <summary>
/// PROVISIONAL platform authorization for the SA-03 routes, until SA-02 (Agent A) lands the real
/// policies and the bootstrap of platform operators. Deny by default: a request needs an
/// authenticated user whose token carries the <see cref="ClaimType"/> claim with the exact permission.
/// No Buildy flow issues that claim today, so every route answers 401/403 to everybody, tenant
/// Owners and Admins included. Tenant roles never satisfy it: they come in the role claim and are
/// mapped by RolePermissionMap, which has no platform permission.
/// When SA-02 lands, replace <see cref="Require"/> with its policies and keep the permission names
/// agreed in docs/platform-admin/api-contracts.md.
/// </summary>
public static class PlatformAdminAuthorization
{
    public const string ClaimType = "platform_permission";

    public const string TenantsRead = "platform.tenants.read";
    public const string TenantsStatusWrite = "platform.tenants.status.write";
    public const string UsersRead = "platform.users.read";
    public const string UsersSupport = "platform.users.support";
    public const string MembershipsRead = "platform.memberships.read";
    public const string MembershipsRolesWrite = "platform.memberships.roles.write";

    public static TBuilder RequirePlatformPermission<TBuilder>(this TBuilder builder, string permission)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(policy => Require(policy, permission));

    public static void Require(AuthorizationPolicyBuilder policy, string permission)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);
        policy.RequireAuthenticatedUser();
        policy.RequireClaim(ClaimType, permission);
    }
}
