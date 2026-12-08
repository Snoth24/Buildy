using System.Security.Claims;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Infrastructure;
using Buildy.BuildingBlocks.Infrastructure.MultiTenancy;
using Buildy.BuildingBlocks.Infrastructure.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Buildy.BuildingBlocks.Tests;

public sealed class TenantAndSecurityContractTests
{
    [Fact]
    public void Tenant_context_resolves_the_authenticated_tenant_claim()
    {
        var tenantId = Guid.NewGuid();
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(TenantClaimTypes.TenantId, tenantId.ToString())],
                authenticationType: "Bearer"))
        };
        var context = new BuildyTenantContext(new HttpContextAccessor { HttpContext = httpContext });

        Assert.True(context.IsResolved);
        Assert.Equal(tenantId, context.TenantId);
    }

    [Fact]
    public void Tenant_context_setter_resolves_once_for_public_host_flows()
    {
        var tenantId = Guid.NewGuid();
        var context = new BuildyTenantContext(new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext()
        });

        context.Set(tenantId);

        Assert.True(context.IsResolved);
        Assert.Equal(tenantId, context.TenantId);
        Assert.Throws<InvalidOperationException>(() => context.Set(Guid.NewGuid()));
    }

    [Fact]
    public void Default_roles_receive_only_their_documented_permissions()
    {
        var expectedPermissionsByRole = new Dictionary<string, IReadOnlyCollection<string>>
        {
            ["Owner"] = Permissions.All,
            ["Admin"] = Permissions.All
                .Where(permission => permission != Permissions.BillingManage)
                .ToArray(),
            ["Editor"] =
            [
                Permissions.SitesRead,
                Permissions.SitesWrite,
                Permissions.SitesPublish,
                Permissions.LeadsRead,
                Permissions.MediaManage,
                Permissions.AiUse
            ],
            ["Viewer"] = [Permissions.SitesRead, Permissions.LeadsRead]
        };

        foreach (var (role, expectedPermissions) in expectedPermissionsByRole)
        {
            Assert.Equal(
                expectedPermissions.Order(StringComparer.Ordinal),
                RolePermissionMap.GetPermissions(role).Order(StringComparer.Ordinal));
        }

        Assert.Empty(RolePermissionMap.GetPermissions("unknown"));
    }

    [Fact]
    public void Current_user_reads_the_subject_and_role_claims()
    {
        var userId = Guid.NewGuid();
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("sub", userId.ToString()),
                new Claim("role", "Editor")
            ],
            authenticationType: "Bearer"))
        };
        var currentUser = new HttpCurrentUser(
            new HttpContextAccessor { HttpContext = httpContext },
            new DenyAllPlatformAccessRegistry());

        Assert.Equal(userId, currentUser.UserId);
        Assert.Contains("Editor", currentUser.Roles);
        Assert.True(currentUser.HasPermission(Permissions.SitesPublish));
        Assert.False(currentUser.HasPermission(Permissions.BillingManage));
    }

    [Fact]
    public async Task Tenant_owner_claim_does_not_grant_platform_permissions()
    {
        var userId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("sub", userId.ToString()),
            new Claim(TenantClaimTypes.TenantId, tenantId.ToString()),
            new Claim("role", "Owner")
        ],
        authenticationType: "Bearer"));
        var currentUser = new HttpCurrentUser(
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = principal } },
            new DenyAllPlatformAccessRegistry());
        var handler = new PermissionAuthorizationHandler(currentUser);
        var authorization = new AuthorizationHandlerContext(
            [new PermissionRequirement(PlatformPermissions.BillingRead)],
            principal,
            null);

        await handler.HandleAsync(authorization);

        Assert.False(authorization.HasSucceeded);
        Assert.True(currentUser.HasPermission(Permissions.BillingManage));
        Assert.False(currentUser.HasPermission(PlatformPermissions.BillingRead));
    }

    [Fact]
    public void Platform_session_uses_platform_grants_and_cannot_use_tenant_permissions()
    {
        var userId = Guid.NewGuid();
        var sessionId = Guid.NewGuid().ToString("D");
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("sub", userId.ToString()),
            new Claim("jti", sessionId),
            new Claim(PlatformClaimTypes.Session, "true"),
            new Claim(PlatformClaimTypes.Role, PlatformRoles.Billing)
        ],
        authenticationType: "Bearer"));
        var accessRegistry = new TestPlatformAccessRegistry(
            new Dictionary<Guid, IReadOnlyCollection<string>>
            {
                [userId] = [PlatformRoles.Billing]
            },
            []);
        var httpContext = new DefaultHttpContext { User = principal };
        var currentUser = new HttpCurrentUser(new HttpContextAccessor { HttpContext = httpContext }, accessRegistry);
        var tenantContext = new BuildyTenantContext(new HttpContextAccessor { HttpContext = httpContext });

        Assert.Empty(currentUser.Roles);
        Assert.False(tenantContext.IsResolved);
        Assert.True(currentUser.HasPermission(PlatformPermissions.BillingRead));
        Assert.True(currentUser.HasPermission(PlatformPermissions.BillingPaymentsConfirm));
        Assert.False(currentUser.HasPermission(PlatformPermissions.MembershipRolesWrite));
        Assert.False(currentUser.HasPermission(Permissions.SitesWrite));
    }

    [Fact]
    public void Platform_role_claim_without_a_platform_session_marker_is_denied()
    {
        var userId = Guid.NewGuid();
        var sessionId = Guid.NewGuid().ToString("D");
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("sub", userId.ToString()),
            new Claim("jti", sessionId),
            new Claim(PlatformClaimTypes.Role, PlatformRoles.SuperAdmin)
        ],
        authenticationType: "Bearer"));
        var accessRegistry = new TestPlatformAccessRegistry(
            new Dictionary<Guid, IReadOnlyCollection<string>>
            {
                [userId] = [PlatformRoles.SuperAdmin]
            },
            []);
        var currentUser = new HttpCurrentUser(
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = principal } },
            accessRegistry);

        Assert.False(currentUser.HasPermission(PlatformPermissions.TenantsRead));
    }

    [Fact]
    public void Platform_roles_receive_only_their_documented_permissions()
    {
        Assert.True(PlatformRolePermissionMap.HasPermission(
            [PlatformRoles.Support],
            PlatformPermissions.UsersSupport));
        Assert.False(PlatformRolePermissionMap.HasPermission(
            [PlatformRoles.Support],
            PlatformPermissions.BillingRead));
        Assert.True(PlatformRolePermissionMap.HasPermission(
            [PlatformRoles.Billing],
            PlatformPermissions.BillingPaymentsConfirm));
        Assert.False(PlatformRolePermissionMap.HasPermission(
            [PlatformRoles.Billing],
            PlatformPermissions.MembershipRolesWrite));
        Assert.Empty(PlatformRolePermissionMap.GetPermissions("unknown"));
    }

    [Fact]
    public void Revoked_platform_session_cannot_use_platform_permissions()
    {
        var userId = Guid.NewGuid();
        var sessionId = Guid.NewGuid().ToString("D");
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("sub", userId.ToString()),
            new Claim("jti", sessionId),
            new Claim(PlatformClaimTypes.Session, "true"),
            new Claim(PlatformClaimTypes.Role, PlatformRoles.SuperAdmin)
        ],
        authenticationType: "Bearer"));
        var accessRegistry = new TestPlatformAccessRegistry(
            new Dictionary<Guid, IReadOnlyCollection<string>>
            {
                [userId] = [PlatformRoles.SuperAdmin]
            },
            [sessionId]);
        var currentUser = new HttpCurrentUser(
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = principal } },
            accessRegistry);

        Assert.False(currentUser.HasPermission(PlatformPermissions.TenantsRead));
    }

    [Fact]
    public async Task Permission_handler_requires_authentication_and_a_matching_role()
    {
        var permission = new PermissionRequirement(Permissions.SitesWrite);
        var authenticatedUser = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("role", "Editor")],
            authenticationType: "Bearer"));
        var currentUser = new StubCurrentUser(["Editor"]);
        var handler = new PermissionAuthorizationHandler(currentUser);
        var authorizedContext = new AuthorizationHandlerContext([permission], authenticatedUser, null);

        await handler.HandleAsync(authorizedContext);

        Assert.True(authorizedContext.HasSucceeded);

        var anonymousContext = new AuthorizationHandlerContext(
            [permission],
            new ClaimsPrincipal(new ClaimsIdentity()),
            null);

        await handler.HandleAsync(anonymousContext);

        Assert.False(anonymousContext.HasSucceeded);
    }

    [Fact]
    public void Core_registration_exposes_shared_tenant_security_and_audit_services()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddBuildyCore();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        Assert.IsAssignableFrom<ITenantContext>(scope.ServiceProvider.GetRequiredService<ITenantContext>());
        Assert.IsAssignableFrom<ITenantContextSetter>(scope.ServiceProvider.GetRequiredService<ITenantContextSetter>());
        Assert.IsAssignableFrom<ICurrentUser>(scope.ServiceProvider.GetRequiredService<ICurrentUser>());
        Assert.IsAssignableFrom<IPlatformAccessRegistry>(scope.ServiceProvider.GetRequiredService<IPlatformAccessRegistry>());
        Assert.IsAssignableFrom<IAuditLogger>(scope.ServiceProvider.GetRequiredService<IAuditLogger>());
        Assert.Contains(
            scope.ServiceProvider.GetServices<IAuthorizationHandler>(),
            handler => handler is PermissionAuthorizationHandler);
    }

    private sealed class TestPlatformAccessRegistry(
        IReadOnlyDictionary<Guid, IReadOnlyCollection<string>> rolesByUser,
        IReadOnlyCollection<string> revokedSessionIds) : IPlatformAccessRegistry
    {
        public IReadOnlyCollection<string> GetRolesForUser(Guid userId) =>
            rolesByUser.TryGetValue(userId, out var roles) ? roles : Array.Empty<string>();

        public bool IsSessionRevoked(string sessionId) =>
            revokedSessionIds.Contains(sessionId, StringComparer.OrdinalIgnoreCase);
    }

    private sealed class StubCurrentUser(IReadOnlyCollection<string> roles) : ICurrentUser
    {
        public Guid UserId => Guid.NewGuid();

        public IReadOnlyCollection<string> Roles { get; } = roles;

        public bool HasPermission(string permission) => RolePermissionMap.HasPermission(Roles, permission);
    }
}
