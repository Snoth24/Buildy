namespace Buildy.BuildingBlocks.Domain.Security;

public static class PlatformPermissions
{
    public const string TenantsRead = "platform.tenants.read";
    public const string TenantsStatusWrite = "platform.tenants.status.write";
    public const string UsersRead = "platform.users.read";
    public const string UsersSupport = "platform.users.support";
    public const string MembershipsRead = "platform.memberships.read";
    public const string MembershipRolesWrite = "platform.memberships.roles.write";
    public const string BillingRead = "platform.billing.read";
    public const string BillingSubscriptionsWrite = "platform.billing.subscriptions.write";
    public const string BillingPaymentsConfirm = "platform.billing.payments.confirm";
    public const string UsageRead = "platform.usage.read";
    public const string AuditRead = "platform.audit.read";
    public const string AuditReadSupport = "platform.audit.read.support";
    public const string AuditReadBilling = "platform.audit.read.billing";
    public const string AccessRolesWrite = "platform.access.roles.write";

    public static IReadOnlyCollection<string> All { get; } = Array.AsReadOnly(new[]
    {
        TenantsRead,
        TenantsStatusWrite,
        UsersRead,
        UsersSupport,
        MembershipsRead,
        MembershipRolesWrite,
        BillingRead,
        BillingSubscriptionsWrite,
        BillingPaymentsConfirm,
        UsageRead,
        AuditRead,
        AuditReadSupport,
        AuditReadBilling,
        AccessRolesWrite
    });

    public static bool IsPlatformPermission(string permission) =>
        permission.StartsWith("platform.", StringComparison.OrdinalIgnoreCase);
}
