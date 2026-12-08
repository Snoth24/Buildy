using System.Net.Mail;
using System.Text;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Identity.Application.PlatformAdmin;
using Buildy.Modules.Identity.Domain.Tenants;
using Buildy.Modules.Identity.Application.Authentication;
using Buildy.Modules.Identity.Infrastructure.Identity;
using Buildy.Modules.Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Buildy.Modules.Identity.Infrastructure.PlatformAdmin;

/// <summary>
/// Global users and memberships of the platform admin panel (SA-04). Account operations go through
/// <see cref="UserManager{TUser}"/> (security stamp, lockout); membership operations are written in a
/// context bound to the membership's tenant, so they cannot touch another tenant. Every change
/// revokes the affected refresh tokens and the cached access state, so that existing access tokens
/// stop working at once (see DependencyInjection.AddAccessTokenStatusChecks).
/// </summary>
public sealed class PlatformUserDirectory(
    IdentityDbContext dbContext,
    UserManager<BuildyUser> userManager,
    RefreshTokenRevoker revoker,
    UserAccessState accessState,
    IIdentityEmailSender emailSender,
    IAuditLogger auditLogger,
    TimeProvider timeProvider,
    ILogger<PlatformUserDirectory> logger) : IPlatformUserDirectory
{
    public async Task<Result<PlatformPage<PlatformUserListItem>>> SearchAsync(
        PlatformUserSearch search,
        CancellationToken ct)
    {
        var term = search.Search?.Trim();
        if (term is { Length: > PlatformTenantSearch.MaxSearchLength })
        {
            return Result<PlatformPage<PlatformUserListItem>>.Failure(PlatformTenantErrors.InvalidSearch);
        }

        var page = Math.Max(1, search.Page);
        var pageSize = Math.Clamp(search.PageSize, 1, PlatformTenantSearch.MaxPageSize);
        var users = dbContext.Users.AsNoTracking();
        if (!string.IsNullOrEmpty(term))
        {
            if (Guid.TryParse(term, out var userId))
            {
                users = users.Where(user => user.Id == userId);
            }
            else
            {
                var normalized = term.ToUpperInvariant();
                users = users.Where(user => user.NormalizedEmail!.Contains(normalized) || user.DisplayName.Contains(term));
            }
        }

        users = search.Status switch
        {
            PlatformUserStatus.Locked => users.Where(user => user.LockedByPlatformAt != null),
            PlatformUserStatus.Active => users.Where(user => user.LockedByPlatformAt == null),
            _ => users
        };

        var totalItems = await users.CountAsync(ct);
        var ordered = (search.Sort, search.Descending) switch
        {
            (PlatformUserSort.DisplayName, false) => users.OrderBy(user => user.DisplayName),
            (PlatformUserSort.DisplayName, true) => users.OrderByDescending(user => user.DisplayName),
            (PlatformUserSort.Email, false) => users.OrderBy(user => user.NormalizedEmail),
            (PlatformUserSort.Email, true) => users.OrderByDescending(user => user.NormalizedEmail),
            (_, false) => users.OrderBy(user => user.CreatedAt),
            _ => users.OrderByDescending(user => user.CreatedAt)
        };

        // Platform read across tenants: memberships are tenant-owned, so the filter is lifted here only.
        var memberships = dbContext.TenantMemberships.IgnoreQueryFilters();
        var rows = await ordered
            .ThenBy(user => user.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(user => new
            {
                user.Id,
                user.DisplayName,
                user.Email,
                user.EmailConfirmed,
                Locked = user.LockedByPlatformAt != null,
                user.CreatedAt,
                ActiveMemberships = memberships.Count(membership => membership.UserId == user.Id && membership.IsActive)
            })
            .ToListAsync(ct);

        var items = rows
            .Select(row => new PlatformUserListItem(
                row.Id,
                row.DisplayName,
                ContactMasking.MaskEmail(row.Email),
                row.EmailConfirmed,
                row.Locked ? PlatformUserStatus.Locked : PlatformUserStatus.Active,
                row.CreatedAt,
                row.ActiveMemberships))
            .ToList();
        var totalPages = totalItems == 0 ? 1 : (int)Math.Ceiling(totalItems / (double)pageSize);
        return Result<PlatformPage<PlatformUserListItem>>.Success(
            new PlatformPage<PlatformUserListItem>(items, page, pageSize, totalItems, totalPages));
    }

    public async Task<Result<PlatformUserDetail>> GetAsync(Guid userId, Guid operatorUserId, CancellationToken ct)
    {
        var detail = await LoadDetailAsync(userId, ct);
        await AuditAsync(
            PlatformAuditActions.UserViewed,
            "User",
            userId,
            detail is null ? "failure" : "success",
            detail is null ? PlatformUserErrors.UserNotFound.Code : "detail",
            ct);
        return detail is null
            ? Result<PlatformUserDetail>.Failure(PlatformUserErrors.UserNotFound)
            : Result<PlatformUserDetail>.Success(detail);
    }

    public Task<Result<PlatformUserDetail>> LockAsync(PlatformUserChange change, CancellationToken ct) =>
        ChangeAccountAsync(PlatformAuditActions.UserLocked, change, async (user, now) =>
        {
            if (user.Id == change.OperatorUserId)
            {
                return (PlatformUserErrors.CannotTargetSelf, null);
            }

            if (user.LockedByPlatformAt is not null)
            {
                return (PlatformUserErrors.AlreadyLocked, null);
            }

            user.LockedByPlatformAt = now;
            user.LockoutEnabled = true;
            user.LockoutEnd = DateTimeOffset.MaxValue; // sign-in fails through the existing lockout check
            var revoked = await EndSessionsAsync(user, now, ct);
            return (null, $"locked; revokedRefreshTokens={revoked}");
        }, ct);

    public Task<Result<PlatformUserDetail>> UnlockAsync(PlatformUserChange change, CancellationToken ct) =>
        ChangeAccountAsync(PlatformAuditActions.UserUnlocked, change, async (user, now) =>
        {
            // Also clears a temporary lockout after failed sign-ins, the usual support request.
            if (user.LockedByPlatformAt is null && !(user.LockoutEnd > now))
            {
                return (PlatformUserErrors.NotLocked, null);
            }

            user.LockedByPlatformAt = null;
            user.LockoutEnd = null;
            user.AccessFailedCount = 0;
            await EnsureSucceededAsync(userManager.UpdateAsync(user));
            return (null, "active");
        }, ct);

    public Task<Result<PlatformUserDetail>> RevokeSessionsAsync(PlatformUserChange change, CancellationToken ct) =>
        ChangeAccountAsync(PlatformAuditActions.UserSessionsRevoked, change, async (user, now) =>
        {
            var revoked = await EndSessionsAsync(user, now, ct);
            return (null, $"revokedRefreshTokens={revoked}");
        }, ct);

    public async Task<Result> SendAccessEmailAsync(PlatformUserChange change, CancellationToken ct)
    {
        const string action = PlatformAuditActions.UserAccessEmailSent;
        if (Validate(change.Reason, change.OperatorUserId) is { } invalid)
        {
            await AuditAsync(action, "User", change.UserId, "failure", invalid.Code, ct);
            return Result.Failure(invalid);
        }

        var user = await userManager.FindByIdAsync(change.UserId.ToString());
        var error = user switch
        {
            null => PlatformUserErrors.UserNotFound,
            { LockedByPlatformAt: not null } => PlatformUserErrors.UserLocked,
            { Email: null or "" } => PlatformUserErrors.EmailDeliveryUnavailable,
            _ => null
        };
        if (error is null)
        {
            // The existing access flow: the same recovery email as /api/auth/forgot-password, but the
            // operator learns whether delivery failed (the public route never says).
            var token = await userManager.GeneratePasswordResetTokenAsync(user!);
            var encoded = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
            try
            {
                var sent = await emailSender.SendPasswordResetAsync(user!.Email!, encoded, ct);
                if (sent.IsFailure)
                {
                    logger.LogError("Platform access email failed with code {ErrorCode}.", sent.Error!.Code);
                    error = PlatformUserErrors.EmailDeliveryUnavailable;
                }
            }
            catch (SmtpException)
            {
                logger.LogError("Platform access email failed with code {ErrorCode}.", "identity.smtp_failure");
                error = PlatformUserErrors.EmailDeliveryUnavailable;
            }
        }

        await AuditAsync(
            action,
            "User",
            change.UserId,
            error is null ? "success" : "failure",
            error?.Code ?? change.Reason!.Trim(),
            ct);
        return error is null ? Result.Success() : Result.Failure(error);
    }

    public async Task<Result<PlatformUserDetail>> SetMembershipActiveAsync(
        PlatformMembershipChange change,
        CancellationToken ct)
    {
        var action = change.Active ? PlatformAuditActions.MembershipActivated : PlatformAuditActions.MembershipDeactivated;
        var failure = Validate(change.Reason, change.OperatorUserId);
        var tenantId = failure is null
            ? await dbContext.TenantMemberships.IgnoreQueryFilters().AsNoTracking()
                .Where(membership => membership.Id == change.MembershipId && membership.UserId == change.UserId)
                .Select(membership => (Guid?)membership.TenantId)
                .SingleOrDefaultAsync(ct)
            : null;
        failure ??= tenantId is null ? PlatformUserErrors.MembershipNotFound : null;

        string? status = null;
        if (failure is null)
        {
            // Written in a context bound to the membership's tenant: no other tenant can be affected.
            await using var tenantContext = revoker.ForTenant(tenantId!.Value);
            var membership = await tenantContext.TenantMemberships.SingleAsync(item => item.Id == change.MembershipId, ct);
            var now = timeProvider.GetUtcNow();
            if (change.Active)
            {
                failure = membership.IsActive ? PlatformUserErrors.MembershipAlreadyActive : null;
                if (failure is null)
                {
                    membership.Activate();
                    status = "active";
                }
            }
            else if (!membership.IsActive)
            {
                failure = PlatformUserErrors.MembershipAlreadyInactive;
            }
            else if (membership.Role == TenantRole.Owner &&
                     !await tenantContext.TenantMemberships.AnyAsync(
                         other => other.Id != membership.Id && other.IsActive && other.Role == TenantRole.Owner, ct))
            {
                failure = PlatformUserErrors.LastOwner; // the Identity rule: a tenant keeps an active owner
            }
            else
            {
                membership.Deactivate();
                var revoked = await RefreshTokenRevoker.RevokeAsync(tenantContext, change.UserId, tenantId.Value, now, ct);
                status = $"inactive; revokedRefreshTokens={revoked}";
            }

            if (failure is null)
            {
                await tenantContext.SaveChangesAsync(ct);
                await accessState.InvalidateAsync(change.UserId, ct);
            }
        }

        await AuditAsync(
            action,
            "TenantMembership",
            change.MembershipId,
            failure is null ? "success" : "failure",
            failure?.Code ?? change.Reason!.Trim(),
            ct,
            status);
        return failure is null
            ? Result<PlatformUserDetail>.Success((await LoadDetailAsync(change.UserId, ct))!)
            : Result<PlatformUserDetail>.Failure(failure);
    }

    /// <summary>
    /// Ends every session of the account: new security stamp (refresh fails everywhere), revoked
    /// refresh token rows (verifiable) and a revocation instant that rejects older access tokens.
    /// Saves the user through <see cref="UserManager{TUser}"/>.
    /// </summary>
    private async Task<int> EndSessionsAsync(BuildyUser user, DateTimeOffset now, CancellationToken ct)
    {
        // JWT nbf has one-second precision: round up, so a token issued in this same second is rejected.
        user.SessionsRevokedAt = new DateTimeOffset(now.UtcTicks - (now.UtcTicks % TimeSpan.TicksPerSecond), TimeSpan.Zero)
            .AddSeconds(1);
        await EnsureSucceededAsync(userManager.UpdateSecurityStampAsync(user));
        return await revoker.RevokeAllAsync(user.Id, now, ct);
    }

    private async Task<Result<PlatformUserDetail>> ChangeAccountAsync(
        string action,
        PlatformUserChange change,
        Func<BuildyUser, DateTimeOffset, Task<(Error? Error, string? Status)>> apply,
        CancellationToken ct)
    {
        var failure = Validate(change.Reason, change.OperatorUserId);
        var user = failure is null ? await userManager.FindByIdAsync(change.UserId.ToString()) : null;
        failure ??= user is null ? PlatformUserErrors.UserNotFound : null;

        string? status = null;
        if (failure is null)
        {
            (failure, status) = await apply(user!, timeProvider.GetUtcNow());
            if (failure is null)
            {
                await accessState.InvalidateAsync(change.UserId, ct);
            }
        }

        await AuditAsync(
            action,
            "User",
            change.UserId,
            failure is null ? "success" : "failure",
            failure?.Code ?? change.Reason!.Trim(),
            ct,
            status);
        return failure is null
            ? Result<PlatformUserDetail>.Success((await LoadDetailAsync(change.UserId, ct))!)
            : Result<PlatformUserDetail>.Failure(failure);
    }

    private async Task<PlatformUserDetail?> LoadDetailAsync(Guid userId, CancellationToken ct)
    {
        var user = await dbContext.Users.AsNoTracking().SingleOrDefaultAsync(item => item.Id == userId, ct);
        if (user is null)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        var memberships = await dbContext.TenantMemberships.IgnoreQueryFilters().AsNoTracking()
            .Where(membership => membership.UserId == userId)
            .Join(
                dbContext.Tenants,
                membership => membership.TenantId,
                tenant => tenant.Id,
                (membership, tenant) => new PlatformUserMembership(
                    membership.Id,
                    tenant.Id,
                    tenant.Name,
                    tenant.Status,
                    membership.Role,
                    membership.IsActive,
                    membership.CreatedAt))
            .OrderBy(membership => membership.CreatedAt)
            .ToListAsync(ct);
        var activeSessions = await dbContext.RefreshTokens.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(token => token.UserId == userId && token.RevokedAt == null && token.ExpiresAt > now, ct);

        return new PlatformUserDetail(
            user.Id,
            user.DisplayName,
            user.Email ?? string.Empty,
            user.EmailConfirmed,
            user.LockedByPlatformAt is null ? PlatformUserStatus.Active : PlatformUserStatus.Locked,
            user.CreatedAt,
            user.LockedByPlatformAt,
            user.LockedByPlatformAt is null && user.LockoutEnd > now ? user.LockoutEnd : null,
            user.SessionsRevokedAt,
            activeSessions,
            memberships);
    }

    private static Error? Validate(string? reason, Guid operatorUserId) =>
        operatorUserId == Guid.Empty ? PlatformTenantErrors.OperatorRequired
        : Tenant.NormalizeStatusReason(reason) is null ? PlatformTenantErrors.ReasonRequired
        : null;

    private static async Task EnsureSucceededAsync(Task<IdentityResult> operation)
    {
        var result = await operation;
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Identity update failed: {string.Join(", ", result.Errors.Select(error => error.Code))}.");
        }
    }

    private Task AuditAsync(
        string action,
        string resourceType,
        Guid resourceId,
        string outcome,
        string reason,
        CancellationToken ct,
        string? status = null)
    {
        // Allowlisted keys only (LoggingAuditLogger): never the email or other personal data.
        var metadata = new Dictionary<string, string>
        {
            ["outcome"] = outcome,
            ["reason"] = reason,
            ["source"] = "platform-admin"
        };
        if (status is not null)
        {
            metadata["status"] = status;
        }

        return auditLogger.LogAsync(new AuditEntry(action, resourceType, resourceId.ToString(), metadata), ct);
    }
}
