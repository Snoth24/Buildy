namespace Buildy.BuildingBlocks.Domain.Security;

public enum PlatformAuditCategory
{
    Support,
    Billing,
    PlatformAccess
}

public enum PlatformAuditOutcome
{
    Succeeded,
    Failed
}

public static class PlatformAuditActions
{
    public const string AuditRead = "audit.read";
    public const string TenantSuspended = "tenant.suspended";
    public const string TenantReactivated = "tenant.reactivated";
    public const string UserLocked = "user.locked";
    public const string UserUnlocked = "user.unlocked";
    public const string SessionRevoked = "session.revoked";
    public const string MembershipRoleChanged = "membership.role.changed";
    public const string SubscriptionPlanChanged = "subscription.plan.changed";
    public const string SubscriptionCancelled = "subscription.cancelled";
    public const string ManualPaymentConfirmed = "payment.manual.confirmed";
    public const string ManualPaymentRejected = "payment.manual.rejected";

    public static bool RequiresReason(string action) =>
        action is TenantSuspended or
            TenantReactivated or
            UserLocked or
            UserUnlocked or
            SessionRevoked or
            MembershipRoleChanged or
            SubscriptionPlanChanged or
            SubscriptionCancelled or
            ManualPaymentConfirmed or
            ManualPaymentRejected;
}

public sealed record PlatformAuditEvent(
    PlatformAuditCategory Category,
    string Permission,
    string Action,
    string ResourceType,
    Guid? ResourceId,
    Guid? TargetTenantId,
    Guid? TargetUserId,
    PlatformAuditOutcome Outcome,
    string? Reason = null);

public sealed record PlatformAuditRecord(
    Guid Id,
    Guid ActorUserId,
    string Permission,
    string Action,
    string ResourceType,
    Guid? ResourceId,
    Guid? TargetTenantId,
    Guid? TargetUserId,
    PlatformAuditCategory Category,
    PlatformAuditOutcome Outcome,
    string? Reason,
    DateTimeOffset OccurredAtUtc,
    string CorrelationId);

public sealed record PlatformAuditPage(
    IReadOnlyCollection<PlatformAuditRecord> Items,
    int Page,
    int PageSize,
    long TotalCount);

public interface IPlatformAuditLogger
{
    Task LogAsync(PlatformAuditEvent auditEvent, CancellationToken cancellationToken);
}

public interface IPlatformAuditQueryService
{
    Task<PlatformAuditPage> GetPageAsync(
        PlatformAuditCategory? category,
        int page,
        int pageSize,
        CancellationToken cancellationToken);
}

public static class PlatformAuditCategoryPermissionMap
{
    public static bool Allows(PlatformAuditCategory category, string permission) =>
        category switch
        {
            PlatformAuditCategory.Support => permission is
                PlatformPermissions.TenantsRead or
                PlatformPermissions.UsersRead or
                PlatformPermissions.UsersSupport or
                PlatformPermissions.MembershipsRead or
                PlatformPermissions.UsageRead or
                PlatformPermissions.AuditReadSupport,
            PlatformAuditCategory.Billing => permission is
                PlatformPermissions.TenantsRead or
                PlatformPermissions.BillingRead or
                PlatformPermissions.BillingSubscriptionsWrite or
                PlatformPermissions.BillingPaymentsConfirm or
                PlatformPermissions.UsageRead or
                PlatformPermissions.AuditReadBilling,
            PlatformAuditCategory.PlatformAccess => permission is
                PlatformPermissions.TenantsStatusWrite or
                PlatformPermissions.MembershipRolesWrite or
                PlatformPermissions.AuditRead or
                PlatformPermissions.AccessRolesWrite,
            _ => false
        };
}
