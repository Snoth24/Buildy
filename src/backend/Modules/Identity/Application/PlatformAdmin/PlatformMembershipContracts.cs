using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Identity.Domain.Tenants;

namespace Buildy.Modules.Identity.Application.PlatformAdmin;

/// <summary>
/// Tenant memberships and their roles in the platform admin panel (SA-05). Only the existing tenant
/// roles (Owner, Admin, Editor, Viewer) can be assigned; their permissions come from the tenant
/// RolePermissionMap and cannot be edited here. Callers must have checked the platform permission.
/// Contract: docs/platform-admin/api-contracts.md.
/// </summary>
public interface IPlatformMembershipDirectory
{
    /// <summary>The tenant roles with the permissions each one grants.</summary>
    IReadOnlyList<PlatformRoleDefinition> GetRoles();

    Task<Result<PlatformPage<PlatformMembershipItem>>> SearchAsync(
        Guid tenantId,
        PlatformMembershipSearch search,
        CancellationToken ct);

    Task<Result<PlatformRoleChangeResult>> ChangeRoleAsync(PlatformRoleChange change, CancellationToken ct);
}

public sealed record PlatformRoleDefinition(TenantRole Role, IReadOnlyList<string> Permissions);

public sealed record PlatformMembershipSearch(
    TenantRole? Role,
    bool? IsActive,
    int Page = 1,
    int PageSize = PlatformTenantSearch.DefaultPageSize);

/// <param name="MaskedEmail">Masked as in every platform list (SA-01).</param>
/// <param name="EffectivePermissions">What the role grants in this tenant (empty while inactive).</param>
public sealed record PlatformMembershipItem(
    Guid MembershipId,
    Guid TenantId,
    Guid UserId,
    string DisplayName,
    string? MaskedEmail,
    TenantRole Role,
    bool IsActive,
    DateTimeOffset CreatedAt,
    IReadOnlyList<string> EffectivePermissions);

/// <param name="Role">The new tenant role, by name (Owner, Admin, Editor or Viewer).</param>
public sealed record PlatformRoleChange(
    Guid TenantId,
    Guid MembershipId,
    string? Role,
    string? Reason,
    Guid OperatorUserId);

/// <param name="GainedPermissions">Permissions the new role adds.</param>
/// <param name="LostPermissions">Permissions the previous role had and the new one does not.</param>
public sealed record PlatformRoleChangeResult(
    PlatformMembershipItem Membership,
    TenantRole PreviousRole,
    IReadOnlyList<string> GainedPermissions,
    IReadOnlyList<string> LostPermissions);

public static class PlatformMembershipErrors
{
    public static readonly Error InvalidRole =
        new("platform.invalid_role", "The role must be Owner, Admin, Editor or Viewer.");

    public static readonly Error MembershipInactive =
        new("platform.membership_inactive", "Activate the membership before changing its role.");

    public static readonly Error RoleUnchanged =
        new("platform.role_unchanged", "The membership already has this role.");

    public static readonly Error CannotTargetSelf =
        new("platform.cannot_target_self", "Operators cannot change the role of their own memberships.");
}
