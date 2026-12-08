using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.Modules.Identity.Application.Authentication;
using Buildy.Modules.Identity.Infrastructure.Authentication;
using Buildy.Modules.Identity.Infrastructure.Identity;
using Buildy.Modules.Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;

namespace Buildy.Modules.Identity.Persistence.Tests;

public sealed class PlatformIdentityServiceTests
{
    [Fact]
    public async Task Configured_operator_with_mfa_receives_a_platform_only_token()
    {
        await using var provider = CreateProvider();
        await using var scope = provider.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<BuildyUser>>();
        var user = await CreateUserAsync(userManager, twoFactorEnabled: true);
        const string code = "123456";
        Assert.True(user.EmailConfirmed);
        Assert.True(await userManager.GetTwoFactorEnabledAsync(user));
        Assert.True(await userManager.CheckPasswordAsync(user, "StrongPassword!123"));
        Assert.True(await userManager.VerifyTwoFactorTokenAsync(
            user,
            TokenOptions.DefaultAuthenticatorProvider,
            code));
        var service = CreateService(
            userManager,
            new TestPlatformAccessRegistry(user.Id, [PlatformRoles.SuperAdmin]),
            environmentName: Environments.Production,
            allowPasswordOnlyInDevelopment: false);

        var result = await service.AuthenticateAsync(
            new PlatformLoginCommand(user.Email!, "StrongPassword!123", code),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var session = result.Value!;
        var token = new JwtSecurityTokenHandler().ReadJwtToken(session.AccessToken);
        Assert.Equal(user.Id, session.UserId);
        Assert.Contains(PlatformRoles.SuperAdmin, session.Roles);
        Assert.Contains(token.Claims, claim =>
            claim.Type == PlatformClaimTypes.Role && claim.Value == PlatformRoles.SuperAdmin);
        Assert.Contains(token.Claims, claim =>
            claim.Type == PlatformClaimTypes.Session && claim.Value == "true");
        Assert.DoesNotContain(token.Claims, claim => claim.Type == TenantClaimTypes.TenantId);
        Assert.DoesNotContain(token.Claims, claim =>
            claim.Type is ClaimTypes.Role or "role" or "roles");
        Assert.Equal(session.SessionId, token.Id);
        Assert.True(token.ValidTo - token.ValidFrom <= TimeSpan.FromMinutes(10));
    }

    [Fact]
    public async Task Password_only_platform_login_is_rejected_outside_development()
    {
        await using var provider = CreateProvider();
        await using var scope = provider.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<BuildyUser>>();
        var user = await CreateUserAsync(userManager, twoFactorEnabled: false);
        var service = CreateService(
            userManager,
            new TestPlatformAccessRegistry(user.Id, [PlatformRoles.SuperAdmin]),
            environmentName: Environments.Production,
            allowPasswordOnlyInDevelopment: true);

        var result = await service.AuthenticateAsync(
            new PlatformLoginCommand(user.Email!, "StrongPassword!123", null),
            CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.InvalidCredentials, result.Error);
    }

    [Fact]
    public async Task Password_only_platform_login_requires_an_explicit_development_override()
    {
        await using var provider = CreateProvider();
        await using var scope = provider.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<BuildyUser>>();
        var user = await CreateUserAsync(userManager, twoFactorEnabled: false);
        var service = CreateService(
            userManager,
            new TestPlatformAccessRegistry(user.Id, [PlatformRoles.SuperAdmin]),
            environmentName: Environments.Development,
            allowPasswordOnlyInDevelopment: true);

        var result = await service.AuthenticateAsync(
            new PlatformLoginCommand(user.Email!, "StrongPassword!123", null),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var token = new JwtSecurityTokenHandler().ReadJwtToken(result.Value!.AccessToken);
        Assert.Contains(token.Claims, claim =>
            claim.Type == PlatformClaimTypes.Role && claim.Value == PlatformRoles.SuperAdmin);
    }

    [Fact]
    public async Task Unconfigured_identity_account_cannot_create_a_platform_session()
    {
        await using var provider = CreateProvider();
        await using var scope = provider.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<BuildyUser>>();
        var user = await CreateUserAsync(userManager, twoFactorEnabled: false);
        var service = CreateService(
            userManager,
            new TestPlatformAccessRegistry(user.Id, []),
            environmentName: Environments.Development,
            allowPasswordOnlyInDevelopment: true);

        var result = await service.AuthenticateAsync(
            new PlatformLoginCommand(user.Email!, "StrongPassword!123", null),
            CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.InvalidCredentials, result.Error);
    }

    [Fact]
    public void Platform_access_configuration_rejects_unknown_and_duplicate_roles()
    {
        var unknownRole = new PlatformAccessOptions
        {
            Operators =
            [
                new PlatformOperatorGrant
                {
                    UserId = Guid.NewGuid().ToString(),
                    Roles = ["platform.owner"]
                }
            ]
        };
        var duplicateUser = Guid.NewGuid().ToString();
        var duplicateGrant = new PlatformAccessOptions
        {
            Operators =
            [
                new PlatformOperatorGrant { UserId = duplicateUser, Roles = [PlatformRoles.Support] },
                new PlatformOperatorGrant { UserId = duplicateUser, Roles = [PlatformRoles.Billing] }
            ]
        };

        Assert.False(PlatformAccessOptions.IsValid(unknownRole));
        Assert.False(PlatformAccessOptions.IsValid(duplicateGrant));
    }

    private static ServiceProvider CreateProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddDbContext<IdentityDbContext>(options =>
            options.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddScoped<ITenantContext, TestTenantContext>();
        services.AddScoped<ICurrentTenant, TestTenantContext>();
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
            })
            .AddEntityFrameworkStores<IdentityDbContext>()
            .AddDefaultTokenProviders();
        services.AddTransient<TestAuthenticatorTokenProvider>();
        services.Configure<IdentityOptions>(options =>
            options.Tokens.ProviderMap[TokenOptions.DefaultAuthenticatorProvider] =
                new TokenProviderDescriptor(typeof(TestAuthenticatorTokenProvider)));

        return services.BuildServiceProvider();
    }

    private static async Task<BuildyUser> CreateUserAsync(
        UserManager<BuildyUser> userManager,
        bool twoFactorEnabled)
    {
        var email = $"operator-{Guid.NewGuid():N}@example.test";
        var user = new BuildyUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            DisplayName = "Platform Operator",
            CreatedAt = TimeProvider.System.GetUtcNow(),
            LockoutEnabled = true
        };
        var created = await userManager.CreateAsync(user, "StrongPassword!123");
        Assert.True(created.Succeeded);

        if (twoFactorEnabled)
        {
            Assert.True((await userManager.SetTwoFactorEnabledAsync(user, true)).Succeeded);
        }

        return user;
    }

    private static PlatformIdentityService CreateService(
        UserManager<BuildyUser> userManager,
        IPlatformAccessRegistry accessRegistry,
        string environmentName,
        bool allowPasswordOnlyInDevelopment)
    {
        var jwtOptions = Options.Create(new JwtOptions
        {
            Issuer = "Buildy.Tests",
            Audience = "Buildy.Api.Tests",
            SigningKey = new string('k', 48)
        });
        var tokenService = new JwtTokenService(jwtOptions, TimeProvider.System);
        var accessOptions = Options.Create(new PlatformAccessOptions
        {
            AccessTokenMinutes = 10,
            AllowPasswordOnlyInDevelopment = allowPasswordOnlyInDevelopment
        });

        return new PlatformIdentityService(
            userManager,
            accessRegistry,
            tokenService,
            accessOptions,
            new TestHostEnvironment(environmentName));
    }

    private sealed class TestPlatformAccessRegistry(
        Guid userId,
        IReadOnlyCollection<string> roles) : IPlatformAccessRegistry
    {
        public IReadOnlyCollection<string> GetRolesForUser(Guid requestedUserId) =>
            requestedUserId == userId ? roles : Array.Empty<string>();

        public bool IsSessionRevoked(string sessionId) => false;
    }

    private sealed class TestTenantContext : ICurrentTenant, ITenantContext
    {
        public Guid? TenantId => null;

        bool ITenantContext.IsResolved => false;

        Guid ITenantContext.TenantId => Guid.Empty;
    }

    private sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;

        public string ApplicationName { get; set; } = "Buildy.Tests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class TestAuthenticatorTokenProvider : IUserTwoFactorTokenProvider<BuildyUser>
    {
        public Task<bool> CanGenerateTwoFactorTokenAsync(
            UserManager<BuildyUser> manager,
            BuildyUser user) =>
            Task.FromResult(true);

        public Task<string> GenerateAsync(
            string purpose,
            UserManager<BuildyUser> manager,
            BuildyUser user) =>
            Task.FromResult("123456");

        public Task<bool> ValidateAsync(
            string purpose,
            string token,
            UserManager<BuildyUser> manager,
            BuildyUser user) =>
            Task.FromResult(token == "123456");
    }
}
