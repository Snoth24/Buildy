using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Infrastructure;
using Buildy.Modules.Identity.Application.Authentication;
using Buildy.Modules.Identity.Application.PlatformAdmin;
using Buildy.BuildingBlocks.Caching;
using Buildy.Modules.Identity.Infrastructure.Authentication;
using Buildy.Modules.Identity.Infrastructure.Audit;
using Buildy.Modules.Identity.Infrastructure.PlatformAdmin;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Buildy.Modules.Identity.Infrastructure.Email;
using Buildy.Modules.Identity.Infrastructure.FeatureFlags;
using Buildy.Modules.Identity.Infrastructure.Identity;
using Buildy.Modules.Identity.Infrastructure.Persistence;
using Buildy.BuildingBlocks.Domain.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Buildy.Modules.Identity.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddIdentityInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("buildydb");
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddBuildyPersistence(connectionString);
        services.AddDbContext<IdentityDbContext>(options =>
            options.UseSqlServer(
                connectionString,
                sql => sql
                    .MigrationsAssembly(typeof(IdentityDbContext).Assembly.FullName)
                    .MigrationsHistoryTable("__EFMigrationsHistory", "identity")));
        services.AddSingleton<DatabaseRedisCacheFeatureFlagState>();
        services.Replace(ServiceDescriptor.Singleton<IRedisCacheFeatureFlag>(provider =>
            provider.GetRequiredService<DatabaseRedisCacheFeatureFlagState>()));
        services.AddHostedService<DatabaseRedisCacheFeatureFlagRefreshService>();

        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(options => !string.IsNullOrWhiteSpace(options.Issuer), "JWT issuer is required.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.Audience), "JWT audience is required.")
            .Validate(options => options.SigningKey.Length >= 32, "JWT signing key must contain at least 32 characters.")
            .Validate(options => options.AccessTokenMinutes is > 0 and <= 60, "JWT access token lifetime must be between 1 and 60 minutes.")
            .Validate(options => options.RefreshTokenDays is > 0 and <= 30, "Refresh token lifetime must be between 1 and 30 days.")
            .ValidateOnStart();

        services.AddOptions<PlatformAccessOptions>()
            .Bind(configuration.GetSection(PlatformAccessOptions.SectionName))
            .Validate(PlatformAccessOptions.IsValid, "Platform access configuration is invalid.")
            .ValidateOnStart();

        services.Replace(ServiceDescriptor.Singleton<IPlatformAccessRegistry, ConfigurationPlatformAccessRegistry>());

        services.AddIdentityCore<BuildyUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<IdentityDbContext>()
            .AddDefaultTokenProviders();

        services.AddScoped<IIdentityService, IdentityService>();
        services.AddScoped<IPlatformIdentityService, PlatformIdentityService>();
        services.AddScoped<IPlatformAuditLogger, PlatformAuditLogger>();
        services.AddScoped<IPlatformAuditQueryService, PlatformAuditQueryService>();
        services.AddScoped<IIdentityEmailSender, SmtpIdentityEmailSender>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IJwtTokenService, JwtTokenService>();

        // SA-03: platform tenant directory and tenant status (suspension).
        services.AddScoped<TenantStatusReader>();
        services.AddScoped<ITenantStatusReader>(provider => provider.GetRequiredService<TenantStatusReader>());
        services.AddScoped<ITenantStatusCache>(provider => provider.GetRequiredService<TenantStatusReader>());
        // The subscription reader is optional: Billing registers ITenantSubscriptionSummaryReader (SA-06).
        services.AddScoped<IPlatformTenantDirectory, PlatformTenantDirectory>();

        // SA-04: platform users and memberships (lock, sessions, access email, membership status).
        services.AddScoped<RefreshTokenRevoker>();
        services.AddScoped<UserAccessState>();
        services.AddScoped<IUserAccessStateReader>(provider => provider.GetRequiredService<UserAccessState>());
        services.AddScoped<IPlatformUserDirectory, PlatformUserDirectory>();
        // SA-05: membership roles and effective permissions.
        services.AddScoped<IPlatformMembershipDirectory, PlatformMembershipDirectory>();
        services.AddAccessTokenStatusChecks();

        return services;
    }

    /// <summary>
    /// Access tokens are stateless and live up to <see cref="JwtOptions.AccessTokenMinutes"/>. So that
    /// platform actions take effect at once, a valid token still fails (401) when:
    /// <list type="bullet">
    /// <item>its <c>tenant_id</c> is suspended (SA-03);</item>
    /// <item>its account is locked by the platform, or its membership in that tenant is inactive (SA-04);</item>
    /// <item>it was issued (nbf) before the account's sessions were revoked (SA-04);</item>
    /// <item>its role is no longer the membership's role in its tenant (SA-05): a refresh issues the new one.</item>
    /// </list>
    /// The portal then tries to refresh, which is refused too. Both states are cached for 30 s and removed
    /// when they change. A lockout after failed sign-ins does not end existing sessions.
    /// </summary>
    public static IServiceCollection AddAccessTokenStatusChecks(this IServiceCollection services)
    {
        services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
        {
            options.Events ??= new JwtBearerEvents();
            var previous = options.Events.OnTokenValidated;
            options.Events.OnTokenValidated = async context =>
            {
                await previous(context);
                if (context.Result is { Failure: not null } || context.Principal is not { } principal)
                {
                    return;
                }

                var services = context.HttpContext.RequestServices;
                var ct = context.HttpContext.RequestAborted;
                Guid? tenantId = Guid.TryParse(principal.FindFirst(TenantClaimTypes.TenantId)?.Value, out var tenant)
                    ? tenant
                    : null;
                if (tenantId is Guid id &&
                    await services.GetRequiredService<ITenantStatusReader>().IsSuspendedAsync(id, ct))
                {
                    context.Fail(IdentityErrors.TenantSuspended.Code);
                    return;
                }

                if (Guid.TryParse(principal.FindFirst("sub")?.Value, out var userId))
                {
                    var access = await services.GetRequiredService<IUserAccessStateReader>().GetAsync(userId, tenantId, ct);
                    var issuedAt = new DateTimeOffset(DateTime.SpecifyKind(context.SecurityToken.ValidFrom, DateTimeKind.Utc));
                    if (access.Rejects(issuedAt))
                    {
                        context.Fail("identity.session_revoked");
                        return;
                    }

                    // SA-05: a tenant token must carry the membership's current role.
                    var roles = principal.Claims
                        .Where(claim => claim.Type is System.Security.Claims.ClaimTypes.Role or "role")
                        .Select(claim => claim.Value)
                        .ToArray();
                    if (access.RejectsRoles(roles))
                    {
                        context.Fail("identity.role_changed");
                    }
                }
            };
        });

        return services;
    }
}
