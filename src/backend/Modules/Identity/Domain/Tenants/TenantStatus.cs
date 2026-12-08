namespace Buildy.Modules.Identity.Domain.Tenants;

/// <summary>
/// Platform status of a tenant (SA-03). A suspended tenant keeps its data, but its members cannot
/// sign in or refresh, its access tokens stop being accepted and its public sites are not served.
/// See docs/platform-admin/tenant-directory.md.
/// </summary>
public enum TenantStatus
{
    Active,
    Suspended
}
