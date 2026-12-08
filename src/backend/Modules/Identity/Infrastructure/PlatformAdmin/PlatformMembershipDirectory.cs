using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Identity.Application.PlatformAdmin;
using Buildy.Modules.Identity.Domain.Tenants;
using Buildy.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Buildy.Modules.Identity.Infrastructure.PlatformAdmin;

/// <summary>
/// Tenant memberships and role assignment of the platform admin panel (SA-05). Reads lift the tenant
/// filter explicitly for one tenant named in the route; the role change is written in a context bound
/// to that tenant, so it is limited to the target membership. The effective permissions are the
/// tenant <see cref="RolePermissionMap"/>: nothing here edits it or grants platform permissions.
/// </summary>
public sealed class PlatformMembershipDirectory(
    IdentityDbContext dbContext,
    RefreshTokenRevoker revoker,
    UserAccessState accessState,
    IAuditLogger auditLogger) : IPlatformMembershipDirectory
{
    private static readonly IReadOnlyList<PlatformRoleDefinition> Roles = Enum.GetValues<TenantRole>()
        .Select(role => new PlatformRoleDefinition(role, PermissionsOf(role)))
        .ToArray();

    public IReadOnlyList<PlatformRoleDefinition> GetRoles() => Roles;

    public async Task<Result<PlatformPage<PlatformMembershipItem>>> SearchAsync(
        Guid tenantId,
        PlatformMembershipSearch search,
        CancellationToken ct)
    {
        if (!await dbContext.Tenants.AnyAsync(tenant => tenant.Id == tenantId, ct))
        {
            return Result<PlatformPage<PlatformMembershipItem>>.Failure(PlatformTenantErrors.TenantNotFound);
        }

        var page = Math.Max(1, search.Page);
        var pageSize = Math.Clamp(search.PageSize, 1, PlatformTenantSearch.MaxPageSize);

        // Platform read of one tenant chosen by the operator: the tenant filter is lifted here only.
        var memberships = dbContext.TenantMemberships.IgnoreQueryFilters().AsNoTracking()
            .Where(membership => membership.TenantId == tenantId);
        if (search.Role is TenantRole role)
        {
            memberships = memberships.Where(membership => membership.Role == role);
        }

        if (search.IsActive is bool active)
        {
            memberships = memberships.Where(membership => membership.IsActive == active);
        }

        var totalItems = await memberships.CountAsync(ct);
        var rows = await memberships
            .OrderByDescending(membership => membership.IsActive)
            .ThenBy(membership => membership.CreatedAt)
            .ThenBy(membership => membership.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Join(
                dbContext.Users,
                membership => membership.UserId,
                user => user.Id,
                (membership, user) => new { Membership = membership, user.DisplayName, user.Email })
            .ToListAsync(ct);

        var items = rows.Select(row => ToItem(row.Membership, row.DisplayName, row.Email)).ToList();
        var totalPages = totalItems == 0 ? 1 : (int)Math.Ceiling(totalItems / (double)pageSize);
        return Result<PlatformPage<PlatformMembershipItem>>.Success(
            new PlatformPage<PlatformMembershipItem>(items, page, pageSize, totalItems, totalPages));
    }

    public async Task<Result<PlatformRoleChangeResult>> ChangeRoleAsync(PlatformRoleChange change, CancellationToken ct)
    {
        var failure = change.OperatorUserId == Guid.Empty ? PlatformTenantErrors.OperatorRequired
            : Tenant.NormalizeStatusReason(change.Reason) is null ? PlatformTenantErrors.ReasonRequired
            : !TryParseRole(change.Role, out _) ? PlatformMembershipErrors.InvalidRole
            : null;
        TryParseRole(change.Role, out var newRole);

        PlatformRoleChangeResult? result = null;
        if (failure is null)
        {
            // Bound to the tenant in the route: a membership of any other tenant is simply not found.
            await using var tenantContext = revoker.ForTenant(change.TenantId);
            var membership = await tenantContext.TenantMemberships
                .SingleOrDefaultAsync(item => item.Id == change.MembershipId && item.TenantId == change.TenantId, ct);
            failure = membership switch
            {
                null => PlatformUserErrors.MembershipNotFound,
                { IsActive: false } => PlatformMembershipErrors.MembershipInactive,
                _ when membership.UserId == change.OperatorUserId => PlatformMembershipErrors.CannotTargetSelf,
                _ when membership.Role == newRole => PlatformMembershipErrors.RoleUnchanged,
                _ => null
            };

            // The Identity rule: a tenant keeps at least one active owner.
            if (failure is null &&
                membership!.Role == TenantRole.Owner &&
                !await tenantContext.TenantMemberships.AnyAsync(
                    other => other.Id != membership.Id && other.IsActive && other.Role == TenantRole.Owner, ct))
            {
                failure = PlatformUserErrors.LastOwner;
            }

            if (failure is null)
            {
                var previousRole = membership!.Role;
                membership.ChangeRole(newRole);
                await tenantContext.SaveChangesAsync(ct);
                // The token carries the role: the JWT validation compares it with this cached state.
                await accessState.InvalidateAsync(membership.UserId, ct);

                var user = await dbContext.Users.AsNoTracking()
                    .Where(item => item.Id == membership.UserId)
                    .Select(item => new { item.DisplayName, item.Email })
                    .SingleAsync(ct);
                var before = PermissionsOf(previousRole);
                var after = PermissionsOf(newRole);
                result = new PlatformRoleChangeResult(
                    ToItem(membership, user.DisplayName, user.Email),
                    previousRole,
                    after.Except(before, StringComparer.Ordinal).ToArray(),
                    before.Except(after, StringComparer.Ordinal).ToArray());
            }
        }

        // Allowlisted keys only: the roles go in status, never the email.
        var metadata = new Dictionary<string, string>
        {
            ["outcome"] = failure is null ? "success" : "failure",
            ["reason"] = failure?.Code ?? change.Reason!.Trim(),
            ["source"] = "platform-admin"
        };
        if (result is not null)
        {
            metadata["status"] = $"{result.PreviousRole}->{result.Membership.Role}";
        }

        await auditLogger.LogAsync(
            new AuditEntry(PlatformAuditActions.MembershipRoleChanged, "TenantMembership", change.MembershipId.ToString(), metadata),
            ct);
        return failure is null
            ? Result<PlatformRoleChangeResult>.Success(result!)
            : Result<PlatformRoleChangeResult>.Failure(failure);
    }

    /// <summary>Only the four role names; numbers and unknown names are rejected.</summary>
    public static bool TryParseRole(string? value, out TenantRole role)
    {
        role = default;
        return !string.IsNullOrWhiteSpace(value) &&
               value.All(char.IsAsciiLetter) &&
               Enum.TryParse(value, ignoreCase: true, out role) &&
               Enum.IsDefined(role);
    }

    private static IReadOnlyList<string> PermissionsOf(TenantRole role) =>
        RolePermissionMap.GetPermissions(role.ToString()).ToArray();

    private static PlatformMembershipItem ToItem(TenantMembership membership, string displayName, string? email) =>
        new(
            membership.Id,
            membership.TenantId,
            membership.UserId,
            displayName,
            ContactMasking.MaskEmail(email),
            membership.Role,
            membership.IsActive,
            membership.CreatedAt,
            membership.IsActive ? PermissionsOf(membership.Role) : []);
}
