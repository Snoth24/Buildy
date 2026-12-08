namespace Buildy.Modules.Identity.Infrastructure.PlatformAdmin;

/// <summary>
/// Audit actions of the platform admin panel (SA-03, SA-04). They go through <c>IAuditLogger</c>
/// with the allowlisted keys outcome, reason, source and status. The actor and correlation id are
/// part of the SA-08 contract (Agent A): see docs/coordination/requests-to-agent-a.md.
/// </summary>
public static class PlatformAuditActions
{
    public const string TenantSuspended = "platform.tenant.suspended";
    public const string TenantReactivated = "platform.tenant.reactivated";

    public const string UserViewed = "platform.user.viewed";
    public const string UserLocked = "platform.user.locked";
    public const string UserUnlocked = "platform.user.unlocked";
    public const string UserSessionsRevoked = "platform.user.sessions_revoked";
    public const string UserAccessEmailSent = "platform.user.access_email_sent";
    public const string MembershipDeactivated = "platform.membership.deactivated";
    public const string MembershipActivated = "platform.membership.activated";
    public const string MembershipRoleChanged = "platform.membership.role_changed";
}
