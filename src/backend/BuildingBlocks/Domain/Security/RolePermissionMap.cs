namespace Buildy.BuildingBlocks.Domain.Security;

public static class RolePermissionMap
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyCollection<string>> PermissionsByRole =
        new Dictionary<string, IReadOnlyCollection<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["Owner"] = Permissions.All,
            ["Admin"] = Array.AsReadOnly(Permissions.All
                .Where(permission => permission != Permissions.BillingManage)
                .ToArray()),
            ["Editor"] = Array.AsReadOnly(new[]
            {
                Permissions.SitesRead,
                Permissions.SitesWrite,
                Permissions.SitesPublish,
                Permissions.LeadsRead,
                Permissions.MediaManage,
                Permissions.AiUse
            }),
            ["Viewer"] = Array.AsReadOnly(new[]
            {
                Permissions.SitesRead,
                Permissions.LeadsRead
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
