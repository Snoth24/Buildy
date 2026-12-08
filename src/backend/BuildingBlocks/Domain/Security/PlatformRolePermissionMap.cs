namespace Buildy.BuildingBlocks.Domain.Security;

public static class PlatformRolePermissionMap
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyCollection<string>> PermissionsByRole =
        new Dictionary<string, IReadOnlyCollection<string>>(StringComparer.OrdinalIgnoreCase)
        {
            [PlatformRoles.SuperAdmin] = PlatformPermissions.All,
            [PlatformRoles.Support] = Array.AsReadOnly(new[]
            {
                PlatformPermissions.TenantsRead,
                PlatformPermissions.UsersRead,
                PlatformPermissions.UsersSupport,
                PlatformPermissions.MembershipsRead,
                PlatformPermissions.UsageRead,
                PlatformPermissions.AuditReadSupport
            }),
            [PlatformRoles.Billing] = Array.AsReadOnly(new[]
            {
                PlatformPermissions.TenantsRead,
                PlatformPermissions.BillingRead,
                PlatformPermissions.BillingSubscriptionsWrite,
                PlatformPermissions.BillingPaymentsConfirm,
                PlatformPermissions.UsageRead,
                PlatformPermissions.AuditReadBilling
            })
        };

    public static IReadOnlyCollection<string> GetPermissions(string role) =>
        PermissionsByRole.TryGetValue(role, out var permissions)
            ? permissions
            : Array.Empty<string>();

    public static bool HasPermission(IEnumerable<string> roles, string permission)
    {
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);

        return roles.Any(role => GetPermissions(role)
            .Contains(permission, StringComparer.OrdinalIgnoreCase));
    }
}
