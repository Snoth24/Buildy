using System.Text;
using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Caching;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Identity.Application.Authentication;
using Buildy.Modules.Identity.Domain.Tenants;
using Buildy.Modules.Identity.Infrastructure.Identity;
using Buildy.Modules.Identity.Infrastructure.Persistence;
using Buildy.Modules.Identity.Infrastructure.PlatformAdmin;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.WebUtilities;
using System.Net.Mail;

namespace Buildy.Modules.Identity.Infrastructure.Authentication;

public sealed class IdentityService(
    UserManager<BuildyUser> userManager,
    IdentityDbContext dbContext,
    ITenantContext tenantContext,
    ITenantContextSetter tenantContextSetter,
    IJwtTokenService jwtTokenService,
    IIdentityEmailSender emailSender,
    IAuditLogger auditLogger,
    ICacheService cacheService,
    IOptions<JwtOptions> jwtOptions,
    TimeProvider timeProvider,
    ILogger<IdentityService> logger,
    UserAccessState? accessState = null) : IIdentityService
{
    public async Task<Result<AuthenticationSession>> RegisterAsync(
        RegisterUserCommand command,
        CancellationToken cancellationToken)
    {
        var displayName = command.DisplayName.Trim();
        var tenantName = command.TenantName.Trim();
        if (displayName.Length is 0 or > 200 || tenantName.Length is 0 or > 200)
        {
            return Result<AuthenticationSession>.Failure(IdentityErrors.InvalidProfile);
        }

        if (await userManager.FindByEmailAsync(command.Email) is not null)
        {
            return Result<AuthenticationSession>.Failure(IdentityErrors.EmailAlreadyRegistered);
        }

        var now = timeProvider.GetUtcNow();
        var tenantId = Guid.NewGuid();
        tenantContextSetter.Set(tenantId);

        await using var transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        var user = new BuildyUser
        {
            Id = Guid.NewGuid(),
            UserName = command.Email.Trim(),
            Email = command.Email.Trim(),
            DisplayName = displayName,
            CreatedAt = now,
            EmailConfirmed = false,
            LockoutEnabled = true
        };
        var createResult = await userManager.CreateAsync(user, command.Password);
        if (!createResult.Succeeded)
        {
            return Result<AuthenticationSession>.Failure(
                createResult.Errors.Any(error => error.Code is "DuplicateEmail" or "DuplicateUserName")
                    ? IdentityErrors.EmailAlreadyRegistered
                    : new Error("identity.registration_invalid", "The registration details do not meet account requirements."));
        }

        var tenant = new Tenant(tenantId, tenantName, now);
        var membership = new TenantMembership(
            Guid.NewGuid(),
            tenantId,
            user.Id,
            TenantRole.Owner,
            now);
        dbContext.Tenants.Add(tenant);
        dbContext.TenantMemberships.Add(membership);
        var session = CreateSession(user, tenantId, TenantRole.Owner);
        await dbContext.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        await auditLogger.LogAsync(
            new AuditEntry(AuditActions.UserRegistered, "Tenant", tenantId.ToString(), null),
            cancellationToken);

        return Result<AuthenticationSession>.Success(session);
    }

    public async Task<Result<AuthenticationSession>> LoginAsync(
        LoginCommand command,
        CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(command.Email);
        if (user is null)
        {
            await LogLoginAttemptAsync(null, "failure", "account_not_found", cancellationToken);
            return Result<AuthenticationSession>.Failure(IdentityErrors.InvalidCredentials);
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            await LogLoginAttemptAsync(null, "failure", "account_locked", cancellationToken);
            return Result<AuthenticationSession>.Failure(IdentityErrors.InvalidCredentials);
        }

        if (!await userManager.CheckPasswordAsync(user, command.Password))
        {
            if (await userManager.GetLockoutEnabledAsync(user))
            {
                await userManager.AccessFailedAsync(user);
            }

            await LogLoginAttemptAsync(null, "failure", "invalid_credentials", cancellationToken);
            return Result<AuthenticationSession>.Failure(IdentityErrors.InvalidCredentials);
        }

        await userManager.ResetAccessFailedCountAsync(user);

        var memberships = await dbContext.TenantMemberships
            .IgnoreQueryFilters()
            .Where(membership => membership.UserId == user.Id && membership.IsActive)
            .OrderBy(membership => membership.CreatedAt)
            .Join(
                dbContext.Tenants,
                membership => membership.TenantId,
                tenant => tenant.Id,
                (membership, tenant) => new { Membership = membership, tenant.Status })
            .ToListAsync(cancellationToken);
        var candidates = command.TenantId is Guid requestedTenantId
            ? memberships.Where(item => item.Membership.TenantId == requestedTenantId).ToList()
            : memberships;

        if (candidates.Count == 0)
        {
            await LogLoginAttemptAsync(null, "failure", "tenant_membership_missing", cancellationToken);
            return Result<AuthenticationSession>.Failure(IdentityErrors.InvalidCredentials);
        }

        // SA-03: a suspended tenant cannot be entered. Without a requested tenant, the oldest active one
        // is chosen. The password was right, so telling the member why is no disclosure.
        var membership = candidates.FirstOrDefault(item => item.Status == TenantStatus.Active)?.Membership;
        if (membership is null)
        {
            await LogLoginAttemptAsync(user.Id.ToString(), "failure", "tenant_suspended", cancellationToken);
            return Result<AuthenticationSession>.Failure(IdentityErrors.TenantSuspended);
        }

        tenantContextSetter.Set(membership.TenantId);
        await LogLoginAttemptAsync(user.Id.ToString(), "success", "authenticated", cancellationToken);

        return Result<AuthenticationSession>.Success(
            await CreateSessionAsync(user, membership.TenantId, membership.Role, cancellationToken));
    }

    public async Task<Result<AuthenticationSession>> RefreshAsync(
        string refreshToken,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return Result<AuthenticationSession>.Failure(IdentityErrors.InvalidRefreshToken);
        }

        var tokenHash = JwtTokenService.HashRefreshToken(refreshToken);
        var storedToken = await dbContext.RefreshTokens
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);
        var now = timeProvider.GetUtcNow();
        if (storedToken is null || !storedToken.IsActive(now))
        {
            return Result<AuthenticationSession>.Failure(IdentityErrors.InvalidRefreshToken);
        }

        // SA-03: suspension revokes the tenant's refresh tokens; this also covers one issued meanwhile.
        if (await dbContext.Tenants.AnyAsync(
                tenant => tenant.Id == storedToken.TenantId && tenant.Status == TenantStatus.Suspended,
                cancellationToken))
        {
            return Result<AuthenticationSession>.Failure(IdentityErrors.InvalidRefreshToken);
        }

        tenantContextSetter.Set(storedToken.TenantId);
        var membership = await dbContext.TenantMemberships
            .SingleOrDefaultAsync(
                item => item.UserId == storedToken.UserId && item.IsActive,
                cancellationToken);
        var user = membership is null
            ? null
            : await userManager.FindByIdAsync(storedToken.UserId.ToString());
        if (membership is null ||
            user is null ||
            !string.Equals(
                storedToken.UserSecurityStamp,
                user.SecurityStamp,
                StringComparison.Ordinal))
        {
            return Result<AuthenticationSession>.Failure(IdentityErrors.InvalidRefreshToken);
        }

        storedToken.Revoke(now);
        var session = CreateSession(user, storedToken.TenantId, membership.Role);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<AuthenticationSession>.Failure(IdentityErrors.InvalidRefreshToken);
        }

        return Result<AuthenticationSession>.Success(session);
    }

    public async Task<Result> RevokeRefreshTokenAsync(
        string refreshToken,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return Result.Failure(IdentityErrors.InvalidRefreshToken);
        }

        var tokenHash = JwtTokenService.HashRefreshToken(refreshToken);
        var storedToken = await dbContext.RefreshTokens
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);
        if (storedToken is null || !storedToken.IsActive(timeProvider.GetUtcNow()))
        {
            return Result.Failure(IdentityErrors.InvalidRefreshToken);
        }

        tenantContextSetter.Set(storedToken.TenantId);
        storedToken.Revoke(timeProvider.GetUtcNow());
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> RequestPasswordResetAsync(
        string email,
        CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            return Result.Success();
        }

        var identityToken = await userManager.GeneratePasswordResetTokenAsync(user);
        var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(identityToken));
        try
        {
            var result = await emailSender.SendPasswordResetAsync(user.Email!, encodedToken, cancellationToken);
            if (result.IsFailure)
            {
                logger.LogError("Password recovery email delivery failed with code {ErrorCode}.", result.Error!.Code);
            }
        }
        catch (SmtpException)
        {
            logger.LogError("Password recovery email delivery failed with code {ErrorCode}.", "identity.smtp_failure");
        }

        return Result.Success();
    }

    public async Task<Result> ResetPasswordAsync(
        PasswordResetCommand command,
        CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(command.Email);
        if (user is null)
        {
            return Result.Failure(IdentityErrors.InvalidResetToken);
        }

        string decodedToken;
        try
        {
            decodedToken = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(command.Token));
        }
        catch (FormatException)
        {
            return Result.Failure(IdentityErrors.InvalidResetToken);
        }

        var resetResult = await userManager.ResetPasswordAsync(user, decodedToken, command.NewPassword);
        return resetResult.Succeeded
            ? Result.Success()
            : Result.Failure(IdentityErrors.InvalidResetToken);
    }

    public async Task<Result<UserProfile>> GetProfileAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty)
        {
            return Result<UserProfile>.Failure(IdentityErrors.UserNotFound);
        }

        var membership = await GetCachedTenantRoleAsync(userId, cancellationToken);
        var user = membership is null ? null : await userManager.FindByIdAsync(userId.ToString());
        return user is null || membership is null
            ? Result<UserProfile>.Failure(IdentityErrors.UserNotFound)
            : Result<UserProfile>.Success(ToProfile(user, membership));
    }

    public async Task<Result<UserProfile>> UpdateProfileAsync(
        Guid userId,
        string displayName,
        CancellationToken cancellationToken)
    {
        var normalizedDisplayName = displayName.Trim();
        if (normalizedDisplayName.Length is 0 or > 200)
        {
            return Result<UserProfile>.Failure(IdentityErrors.InvalidProfile);
        }

        var membership = await dbContext.TenantMemberships
            .SingleOrDefaultAsync(item => item.UserId == userId && item.IsActive, cancellationToken);
        var user = membership is null ? null : await userManager.FindByIdAsync(userId.ToString());
        if (user is null || membership is null)
        {
            return Result<UserProfile>.Failure(IdentityErrors.UserNotFound);
        }

        user.DisplayName = normalizedDisplayName;
        var updateResult = await userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return Result<UserProfile>.Failure(IdentityErrors.InvalidProfile);
        }

        await auditLogger.LogAsync(
            new AuditEntry(
                AuditActions.SettingsChanged,
                "UserProfile",
                user.Id.ToString(),
                new Dictionary<string, string> { ["field"] = "displayName" }),
            cancellationToken);

        return Result<UserProfile>.Success(ToProfile(user, membership));
    }

    public async Task<Result<UserProfile>> GetTenantUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        var membership = await GetCachedTenantRoleAsync(userId, cancellationToken);
        var user = membership is null ? null : await userManager.FindByIdAsync(userId.ToString());
        return user is null || membership is null
            ? Result<UserProfile>.Failure(IdentityErrors.UserNotFound)
            : Result<UserProfile>.Success(ToProfile(user, membership));
    }

    public async Task<Result> ChangeTenantRoleAsync(
        Guid userId,
        TenantRole role,
        bool requesterIsOwner,
        CancellationToken cancellationToken)
    {
        if (role == TenantRole.Owner && !requesterIsOwner)
        {
            return Result.Failure(IdentityErrors.RoleChangeForbidden);
        }

        var membership = await dbContext.TenantMemberships
            .SingleOrDefaultAsync(item => item.UserId == userId && item.IsActive, cancellationToken);
        if (membership is null)
        {
            return Result.Failure(IdentityErrors.UserNotFound);
        }

        if (membership.Role == TenantRole.Owner && !requesterIsOwner)
        {
            return Result.Failure(IdentityErrors.RoleChangeForbidden);
        }

        if (membership.Role == TenantRole.Owner && role != TenantRole.Owner)
        {
            var ownerCount = await dbContext.TenantMemberships
                .CountAsync(item => item.IsActive && item.Role == TenantRole.Owner, cancellationToken);
            if (ownerCount <= 1)
            {
                return Result.Failure(IdentityErrors.LastOwner);
            }
        }

        var previousRole = membership.Role;
        membership.ChangeRole(role);
        await dbContext.SaveChangesAsync(cancellationToken);
        await cacheService.RemoveByTagAsync("identity:roles", cancellationToken);
        await cacheService.RemoveByTagAsync("identity:permissions", cancellationToken);
        if (accessState is not null)
        {
            // SA-05: the JWT validation compares the token role with this cached state.
            await accessState.InvalidateAsync(userId, cancellationToken);
        }

        if (previousRole != role)
        {
            await auditLogger.LogAsync(
                new AuditEntry(
                    AuditActions.SettingsChanged,
                    "TenantMembership",
                    userId.ToString(),
                    new Dictionary<string, string> { ["field"] = "role" }),
                cancellationToken);
        }

        return Result.Success();
    }

    private Task<CachedTenantRoleAssignment?> GetCachedTenantRoleAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (!tenantContext.IsResolved || tenantContext.TenantId == Guid.Empty)
        {
            return QueryTenantRoleAsync(userId, cancellationToken);
        }

        return cacheService.GetOrCreateAsync(
            $"identity:roles:{userId:D}",
            token => new ValueTask<CachedTenantRoleAssignment?>(
                QueryTenantRoleAsync(userId, token)),
            new CacheOptions { Expiration = TimeSpan.FromMinutes(1) },
            ["identity:roles"],
            cancellationToken);
    }

    private async Task<CachedTenantRoleAssignment?> QueryTenantRoleAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var membership = await dbContext.TenantMemberships
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.UserId == userId && item.IsActive, cancellationToken);
        return membership is null
            ? null
            : new CachedTenantRoleAssignment(membership.TenantId, membership.Role);
    }

    private Task LogLoginAttemptAsync(
        string? userId,
        string outcome,
        string reason,
        CancellationToken cancellationToken) =>
        auditLogger.LogAsync(
            new AuditEntry(
                AuditActions.UserLogin,
                "User",
                userId,
                new Dictionary<string, string>
                {
                    ["outcome"] = outcome,
                    ["reason"] = reason
                }),
            cancellationToken);

    private async Task<AuthenticationSession> CreateSessionAsync(
        BuildyUser user,
        Guid tenantId,
        TenantRole role,
        CancellationToken cancellationToken)
    {
        var session = CreateSession(user, tenantId, role);
        await dbContext.SaveChangesAsync(cancellationToken);
        return session;
    }

    private AuthenticationSession CreateSession(BuildyUser user, Guid tenantId, TenantRole role)
    {
        var now = timeProvider.GetUtcNow();
        var refreshExpiresAt = now.AddDays(jwtOptions.Value.RefreshTokenDays);
        var refreshToken = JwtTokenService.GenerateRefreshToken();
        dbContext.RefreshTokens.Add(new RefreshToken(
            Guid.NewGuid(),
            tenantId,
            user.Id,
            JwtTokenService.HashRefreshToken(refreshToken),
            user.SecurityStamp ?? string.Empty,
            now,
            refreshExpiresAt));

        return jwtTokenService.CreateSession(user, tenantId, role, refreshToken, refreshExpiresAt);
    }

    private static UserProfile ToProfile(BuildyUser user, CachedTenantRoleAssignment membership) =>
        new(user.Id, user.DisplayName, user.Email ?? string.Empty, membership.TenantId, membership.Role);

    private static UserProfile ToProfile(BuildyUser user, TenantMembership membership) =>
        new(user.Id, user.DisplayName, user.Email ?? string.Empty, membership.TenantId, membership.Role);
}
