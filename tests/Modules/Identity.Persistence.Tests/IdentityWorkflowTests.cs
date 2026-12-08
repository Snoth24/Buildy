using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Identity.Application.Authentication;
using Buildy.Modules.Identity.Domain.Tenants;
using Buildy.Modules.Identity.Infrastructure.Authentication;
using Buildy.Modules.Identity.Infrastructure.Email;
using Buildy.Modules.Identity.Infrastructure.Identity;
using Buildy.Modules.Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace Buildy.Modules.Identity.Persistence.Tests;

public sealed class IdentityWorkflowTests
{
    [Fact]
    public async Task Registration_password_reset_and_login_preserve_tenant_membership()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddDbContext<IdentityDbContext>(options =>
            options.UseInMemoryDatabase(Guid.NewGuid().ToString()));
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
        services.AddScoped<TestTenantContext>();
        services.AddScoped<ICurrentTenant>(provider => provider.GetRequiredService<TestTenantContext>());
        services.AddScoped<ITenantContext>(provider => provider.GetRequiredService<TestTenantContext>());
        services.AddScoped<ITenantContextSetter>(provider => provider.GetRequiredService<TestTenantContext>());
        services.AddScoped<ICacheService, TestCacheService>();
        services.AddScoped<IIdentityService, IdentityService>();
        services.AddScoped<IIdentityEmailSender, CapturingIdentityEmailSender>();
        services.AddScoped<IAuditLogger, TestAuditLogger>();
        services.AddSingleton(TimeProvider.System);
        services.Configure<JwtOptions>(options =>
        {
            options.Issuer = "Buildy.Tests";
            options.Audience = "Buildy.Api.Tests";
            options.SigningKey = new string('k', 48);
            options.AccessTokenMinutes = 15;
            options.RefreshTokenDays = 7;
        });
        services.AddSingleton<IJwtTokenService, JwtTokenService>();

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
        var auditLogger = (TestAuditLogger)scope.ServiceProvider.GetRequiredService<IAuditLogger>();
        var emailSender = (CapturingIdentityEmailSender)scope.ServiceProvider
            .GetRequiredService<IIdentityEmailSender>();

        var registration = await identity.RegisterAsync(
            new RegisterUserCommand(
                "Buildy Test Tenant",
                "Test Owner",
                "owner@example.test",
                "StrongPassword!123"),
            CancellationToken.None);

        Assert.True(registration.IsSuccess);
        Assert.Equal("Owner", registration.Value!.User.Role.ToString());
        var tenantId = registration.Value.User.TenantId;
        var registrationRefresh = await identity.RefreshAsync(
            registration.Value.RefreshToken,
            CancellationToken.None);
        Assert.True(registrationRefresh.IsSuccess);
        Assert.NotEqual(registration.Value.RefreshToken, registrationRefresh.Value!.RefreshToken);

        await identity.RequestPasswordResetAsync("owner@example.test", CancellationToken.None);
        Assert.NotNull(emailSender.Token);
        var reset = await identity.ResetPasswordAsync(
            new PasswordResetCommand(
                "owner@example.test",
                emailSender.Token!,
                "UpdatedPassword!456"),
            CancellationToken.None);
        Assert.True(reset.IsSuccess);
        var preResetRefresh = await identity.RefreshAsync(
            registrationRefresh.Value!.RefreshToken,
            CancellationToken.None);
        Assert.True(preResetRefresh.IsFailure);

        var oldPasswordLogin = await identity.LoginAsync(
            new LoginCommand("owner@example.test", "StrongPassword!123", tenantId),
            CancellationToken.None);
        var newPasswordLogin = await identity.LoginAsync(
            new LoginCommand("owner@example.test", "UpdatedPassword!456", tenantId),
            CancellationToken.None);

        Assert.True(oldPasswordLogin.IsFailure);
        Assert.True(newPasswordLogin.IsSuccess);
        Assert.Equal(tenantId, newPasswordLogin.Value!.User.TenantId);

        var profileUpdate = await identity.UpdateProfileAsync(
            newPasswordLogin.Value.User.Id,
            "Updated Owner",
            CancellationToken.None);
        Assert.True(profileUpdate.IsSuccess);

        var secondUser = new BuildyUser
        {
            Id = Guid.NewGuid(),
            UserName = "editor@example.test",
            Email = "editor@example.test",
            DisplayName = "Test Editor",
            CreatedAt = TimeProvider.System.GetUtcNow()
        };
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<BuildyUser>>();
        var secondUserCreated = await userManager.CreateAsync(secondUser, "StrongPassword!789");
        Assert.True(secondUserCreated.Succeeded);
        var dbContext = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        dbContext.TenantMemberships.Add(new TenantMembership(
            Guid.NewGuid(),
            tenantId,
            secondUser.Id,
            TenantRole.Editor,
            TimeProvider.System.GetUtcNow()));
        await dbContext.SaveChangesAsync();

        var profileBeforeRoleChange = await identity.GetTenantUserAsync(
            secondUser.Id,
            CancellationToken.None);
        Assert.Equal(TenantRole.Editor, profileBeforeRoleChange.Value!.Role);

        var roleChange = await identity.ChangeTenantRoleAsync(
            secondUser.Id,
            TenantRole.Admin,
            requesterIsOwner: true,
            CancellationToken.None);
        Assert.True(roleChange.IsSuccess);

        var profileAfterRoleChange = await identity.GetTenantUserAsync(
            secondUser.Id,
            CancellationToken.None);
        Assert.Equal(TenantRole.Admin, profileAfterRoleChange.Value!.Role);

        var rotated = await identity.RefreshAsync(newPasswordLogin.Value.RefreshToken, CancellationToken.None);
        Assert.True(rotated.IsSuccess);
        Assert.NotEqual(newPasswordLogin.Value.RefreshToken, rotated.Value!.RefreshToken);

        var replayed = await identity.RefreshAsync(newPasswordLogin.Value.RefreshToken, CancellationToken.None);
        Assert.True(replayed.IsFailure);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var failedLogin = await identity.LoginAsync(
                new LoginCommand("owner@example.test", "WrongPassword!999", tenantId),
                CancellationToken.None);
            Assert.True(failedLogin.IsFailure);
        }

        var lockedLogin = await identity.LoginAsync(
            new LoginCommand("owner@example.test", "UpdatedPassword!456", tenantId),
            CancellationToken.None);
        Assert.True(lockedLogin.IsFailure);
        Assert.Contains(auditLogger.Entries, entry =>
            entry.Action == AuditActions.UserLogin &&
            entry.Metadata?["reason"] == "account_locked");
        Assert.Contains(auditLogger.Entries, entry =>
            entry.Action == AuditActions.UserLogin &&
            entry.Metadata?["outcome"] == "success");
        Assert.Contains(auditLogger.Entries, entry =>
            entry.Action == AuditActions.SettingsChanged &&
            entry.ResourceType == "UserProfile" &&
            entry.Metadata?["field"] == "displayName");
        Assert.DoesNotContain(auditLogger.Entries, entry =>
            entry.Metadata?.ContainsKey("email") == true);
    }

    private sealed class TestTenantContext : ICurrentTenant, ITenantContext, ITenantContextSetter
    {
        public Guid? TenantId { get; private set; }

        bool ITenantContext.IsResolved => TenantId.HasValue;

        Guid ITenantContext.TenantId => TenantId ?? Guid.Empty;

        public void Set(Guid tenantId) => TenantId = tenantId;
    }

    private sealed class TestCacheService : ICacheService
    {
        private readonly Dictionary<string, CacheEntry> _entries = new(StringComparer.Ordinal);

        public async Task<T> GetOrCreateAsync<T>(
            string key,
            Func<CancellationToken, ValueTask<T>> factory,
            CacheOptions? options = null,
            IEnumerable<string>? tags = null,
            CancellationToken ct = default)
        {
            if (_entries.TryGetValue(key, out var cached))
            {
                return (T)cached.Value!;
            }

            var value = await factory(ct);
            _entries[key] = new CacheEntry(value, tags?.ToHashSet(StringComparer.Ordinal) ?? []);
            return value;
        }

        public Task RemoveAsync(string key, CancellationToken ct = default)
        {
            _entries.Remove(key);
            return Task.CompletedTask;
        }

        public Task RemoveByTagAsync(string tag, CancellationToken ct = default)
        {
            foreach (var key in _entries
                         .Where(item => item.Value.Tags.Contains(tag))
                         .Select(item => item.Key)
                         .ToArray())
            {
                _entries.Remove(key);
            }

            return Task.CompletedTask;
        }

        private sealed record CacheEntry(object? Value, HashSet<string> Tags);
    }

    private sealed class CapturingIdentityEmailSender : IIdentityEmailSender
    {
        public string? Token { get; private set; }

        public Task<Result> SendPasswordResetAsync(
            string email,
            string token,
            CancellationToken cancellationToken)
        {
            Token = token;
            return Task.FromResult(Result.Success());
        }
    }

    private sealed class TestAuditLogger : IAuditLogger
    {
        public List<AuditEntry> Entries { get; } = [];

        public Task LogAsync(AuditEntry entry, CancellationToken cancellationToken)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }
    }
}
