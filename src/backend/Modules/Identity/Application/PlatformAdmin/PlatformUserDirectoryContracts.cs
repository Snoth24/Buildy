using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Identity.Domain.Tenants;

namespace Buildy.Modules.Identity.Application.PlatformAdmin;

/// <summary>
/// Global user and membership administration of the platform admin panel (SA-04). Operations on
/// the <b>account</b> (lock, unlock, revoke sessions, access email) affect every tenant of the person;
/// operations on a <b>membership</b> affect only that tenant. Callers must have checked the platform
/// permission. Contract: docs/platform-admin/api-contracts.md.
/// </summary>
public interface IPlatformUserDirectory
{
    Task<Result<PlatformPage<PlatformUserListItem>>> SearchAsync(PlatformUserSearch search, CancellationToken ct);

    /// <summary>Shows the full email, so every read is audited with the operator.</summary>
    Task<Result<PlatformUserDetail>> GetAsync(Guid userId, Guid operatorUserId, CancellationToken ct);

    Task<Result<PlatformUserDetail>> LockAsync(PlatformUserChange change, CancellationToken ct);

    Task<Result<PlatformUserDetail>> UnlockAsync(PlatformUserChange change, CancellationToken ct);

    Task<Result<PlatformUserDetail>> RevokeSessionsAsync(PlatformUserChange change, CancellationToken ct);

    /// <summary>Re-sends the existing access flow: the password recovery email.</summary>
    Task<Result> SendAccessEmailAsync(PlatformUserChange change, CancellationToken ct);

    Task<Result<PlatformUserDetail>> SetMembershipActiveAsync(PlatformMembershipChange change, CancellationToken ct);
}

public enum PlatformUserStatus
{
    Active,
    Locked
}

public enum PlatformUserSort
{
    CreatedAt,
    DisplayName,
    Email
}

/// <param name="Search">Part of the email or display name, or the exact user id.</param>
public sealed record PlatformUserSearch(
    string? Search,
    PlatformUserStatus? Status,
    PlatformUserSort Sort = PlatformUserSort.CreatedAt,
    bool Descending = true,
    int Page = 1,
    int PageSize = PlatformTenantSearch.DefaultPageSize);

public sealed record PlatformUserChange(Guid UserId, string? Reason, Guid OperatorUserId);

/// <param name="Active">True to reactivate the membership, false to deactivate it.</param>
public sealed record PlatformMembershipChange(
    Guid UserId,
    Guid MembershipId,
    bool Active,
    string? Reason,
    Guid OperatorUserId);

/// <param name="MaskedEmail">Masked in lists (SA-01); the detail shows the full address.</param>
public sealed record PlatformUserListItem(
    Guid Id,
    string DisplayName,
    string? MaskedEmail,
    bool EmailConfirmed,
    PlatformUserStatus Status,
    DateTimeOffset CreatedAt,
    int ActiveMemberships);

public sealed record PlatformUserMembership(
    Guid MembershipId,
    Guid TenantId,
    string TenantName,
    TenantStatus TenantStatus,
    TenantRole Role,
    bool IsActive,
    DateTimeOffset CreatedAt);

/// <param name="ActiveSessions">Refresh tokens still valid, across every tenant.</param>
/// <param name="LockedOutUntil">Temporary lockout after failed sign-ins (not set by the panel).</param>
public sealed record PlatformUserDetail(
    Guid Id,
    string DisplayName,
    string Email,
    bool EmailConfirmed,
    PlatformUserStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LockedAt,
    DateTimeOffset? LockedOutUntil,
    DateTimeOffset? SessionsRevokedAt,
    int ActiveSessions,
    IReadOnlyList<PlatformUserMembership> Memberships);

public static class PlatformUserErrors
{
    public static readonly Error UserNotFound =
        new("platform.user_not_found", "The user was not found.");

    public static readonly Error MembershipNotFound =
        new("platform.membership_not_found", "The membership was not found for this user.");

    public static readonly Error AlreadyLocked =
        new("platform.user_already_locked", "The account is already locked.");

    public static readonly Error NotLocked =
        new("platform.user_not_locked", "The account is not locked.");

    public static readonly Error UserLocked =
        new("platform.user_locked", "Unlock the account before sending an access email.");

    public static readonly Error MembershipAlreadyActive =
        new("platform.membership_already_active", "The membership is already active.");

    public static readonly Error MembershipAlreadyInactive =
        new("platform.membership_already_inactive", "The membership is already inactive.");

    public static readonly Error LastOwner =
        new("platform.last_owner", "The tenant would be left without an active owner.");

    public static readonly Error CannotTargetSelf =
        new("platform.cannot_target_self", "Operators cannot lock their own account.");

    public static readonly Error EmailDeliveryUnavailable =
        new("platform.email_delivery_unavailable", "The access email could not be delivered.");
}
