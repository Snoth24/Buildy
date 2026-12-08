using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Identity.Application.Authentication;
using Buildy.Modules.Identity.Application.PlatformAdmin;
using Buildy.Modules.Identity.Domain.Tenants;
using Buildy.Modules.Identity.Infrastructure.Authentication;
using Buildy.Modules.Identity.Infrastructure.Identity;
using Buildy.Modules.Identity.Infrastructure.Persistence;
using Buildy.Modules.Identity.Infrastructure.PlatformAdmin;
using PlatformAuditActions = Buildy.Modules.Identity.Infrastructure.PlatformAdmin.PlatformAuditActions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Buildy.Modules.Identity.Persistence.Tests;

/// <summary>
/// SA-05: tenant roles with their effective permissions, the memberships of one tenant, and the role
/// change of one membership with the last-owner rule, its audit and the cached state the JWT
/// validation compares with the token role. The platform policies are tested in Api.Tests.
/// </summary>
public sealed class PlatformMembershipDirectoryTests : IAsyncLifetime
{
    private const string Password = "StrongPassword!123";
    private static readonly Guid Operator = Guid.NewGuid();

    private ServiceProvider _provider = null!;
    private AsyncServiceScope _scope;
    private readonly RecordingAuditLogger _audit = new();

    public Task InitializeAsync()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        var databaseName = Guid.NewGuid().ToString();
        services.AddDbContext<IdentityDbContext>(options => options.UseInMemoryDatabase(databaseName));
        services.AddIdentityCore<BuildyUser>(options => options.User.RequireUniqueEmail = true)
            .AddEntityFrameworkStores<IdentityDbContext>()
            .AddDefaultTokenProviders();
        services.AddScoped<TestTenantContext>();
        services.AddScoped<ICurrentTenant>(provider => provider.GetRequiredService<TestTenantContext>());
        services.AddScoped<ITenantContext>(provider => provider.GetRequiredService<TestTenantContext>());
        services.AddScoped<ITenantContextSetter>(provider => provider.GetRequiredService<TestTenantContext>());
        services.AddSingleton<ICacheService, TestCacheService>();
        services.AddScoped<IIdentityService, IdentityService>();
        services.AddScoped<IIdentityEmailSender, NoEmailSender>();
        services.AddSingleton<IAuditLogger>(_audit);
        services.AddSingleton(TimeProvider.System);
        services.Configure<JwtOptions>(options =>
        {
            options.Issuer = "Buildy.Tests";
            options.Audience = "Buildy.Api.Tests";
            options.SigningKey = new string('k', 48);
        });
        services.AddSingleton<IJwtTokenService, JwtTokenService>();
        services.AddScoped<RefreshTokenRevoker>();
        services.AddScoped<UserAccessState>();
        services.AddScoped<IPlatformMembershipDirectory, PlatformMembershipDirectory>();

        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateAsyncScope();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _scope.DisposeAsync();
        await _provider.DisposeAsync();
    }

    [Fact]
    public void Roles_are_the_four_tenant_roles_with_the_tenant_permission_map()
    {
        var roles = Directory.GetRoles().ToDictionary(role => role.Role, role => role.Permissions);

        Assert.Equal([TenantRole.Owner, TenantRole.Admin, TenantRole.Editor, TenantRole.Viewer], roles.Keys);
        Assert.Equal(Permissions.All.Order(), roles[TenantRole.Owner].Order());
        Assert.DoesNotContain(Permissions.BillingManage, roles[TenantRole.Admin]);
        Assert.Equal([Permissions.SitesRead, Permissions.LeadsRead], roles[TenantRole.Viewer]);
        Assert.DoesNotContain(roles.Values.SelectMany(permissions => permissions), permission => permission.StartsWith("platform.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Memberships_of_one_tenant_are_listed_with_masked_emails_and_effective_permissions()
    {
        var owner = await RegisterAsync("Ana SAC", "ana@example.test");
        var other = await RegisterAsync("Bodega SAC", "bodega@example.test");
        var editor = await AddMemberAsync(owner.TenantId, "editor@example.test", TenantRole.Editor);
        await AddMemberAsync(owner.TenantId, "gone@example.test", TenantRole.Admin, active: false);

        var all = await SearchAsync(owner.TenantId, new PlatformMembershipSearch(null, null));
        Assert.Equal(3, all.TotalItems);
        Assert.DoesNotContain(all.Items, item => item.TenantId != owner.TenantId); // nothing of Bodega SAC
        var editorRow = Assert.Single(all.Items, item => item.MembershipId == editor.MembershipId);
        Assert.Equal("e***@example.test", editorRow.MaskedEmail);
        Assert.Contains(Permissions.SitesPublish, editorRow.EffectivePermissions);
        Assert.Empty(Assert.Single(all.Items, item => !item.IsActive).EffectivePermissions); // inactive grants nothing

        Assert.Equal(editor.MembershipId, Assert.Single((await SearchAsync(owner.TenantId, new PlatformMembershipSearch(TenantRole.Editor, null))).Items).MembershipId);
        Assert.Equal(2, (await SearchAsync(owner.TenantId, new PlatformMembershipSearch(null, IsActive: true))).TotalItems);
        Assert.Single((await SearchAsync(other.TenantId, new PlatformMembershipSearch(null, null))).Items);
        Assert.Equal(PlatformTenantErrors.TenantNotFound, (await Directory.SearchAsync(Guid.NewGuid(), new PlatformMembershipSearch(null, null), default)).Error);
    }

    [Fact]
    public async Task Changing_a_role_touches_only_that_membership_and_refresh_carries_the_new_role()
    {
        var owner = await RegisterAsync("Ana SAC", "ana@example.test");
        var other = await RegisterAsync("Bodega SAC", "bodega@example.test");
        var editor = await AddMemberAsync(owner.TenantId, "editor@example.test", TenantRole.Editor);
        await AddMembershipAsync(other.TenantId, editor.UserId, TenantRole.Editor); // same person, another tenant
        var session = (await Identity.LoginAsync(new LoginCommand("editor@example.test", Password, owner.TenantId), default)).Value!;
        Assert.Equal("Editor", (await AccessState.GetAsync(editor.UserId, owner.TenantId)).Role); // cached

        var result = await Directory.ChangeRoleAsync(Change(owner.TenantId, editor.MembershipId, "admin", "Ahora administra el sitio"), default);

        Assert.True(result.IsSuccess, result.Error?.Description);
        Assert.Equal(TenantRole.Editor, result.Value!.PreviousRole);
        Assert.Equal(TenantRole.Admin, result.Value.Membership.Role);
        Assert.Contains(Permissions.UsersManage, result.Value.GainedPermissions);
        Assert.Contains(Permissions.DomainsManage, result.Value.GainedPermissions);
        Assert.Empty(result.Value.LostPermissions);

        var access = await AccessState.GetAsync(editor.UserId, owner.TenantId); // cache was invalidated
        Assert.Equal("Admin", access.Role);
        Assert.True(access.RejectsRoles(["Editor"])); // the old token stops working
        Assert.False(access.RejectsRoles(["Admin"]));
        Assert.Equal("Editor", (await AccessState.GetAsync(editor.UserId, other.TenantId)).Role); // other tenant untouched

        // A refresh is a new request: a fresh scope, as in production.
        await using var refreshScope = _provider.CreateAsyncScope();
        var refreshed = await refreshScope.ServiceProvider.GetRequiredService<IIdentityService>().RefreshAsync(session.RefreshToken, default);
        Assert.True(refreshed.IsSuccess, refreshed.Error?.Description);
        Assert.Equal(TenantRole.Admin, refreshed.Value!.User.Role);

        var audit = Assert.Single(_audit.Entries, entry =>
            entry.Action == PlatformAuditActions.MembershipRoleChanged && entry.Metadata!["outcome"] == "success");
        Assert.Equal(editor.MembershipId.ToString(), audit.ResourceId);
        Assert.Equal("Editor->Admin", audit.Metadata!["status"]);
        Assert.Equal("Ahora administra el sitio", audit.Metadata["reason"]);
    }

    [Fact]
    public async Task Role_changes_keep_an_active_owner_and_reject_invalid_targets()
    {
        var owner = await RegisterAsync("Ana SAC", "ana@example.test");
        var other = await RegisterAsync("Bodega SAC", "bodega@example.test");
        var ownerMembership = (await SearchAsync(owner.TenantId, new PlatformMembershipSearch(TenantRole.Owner, null))).Items.Single().MembershipId;
        var inactive = await AddMemberAsync(owner.TenantId, "gone@example.test", TenantRole.Viewer, active: false);
        var viewer = await AddMemberAsync(owner.TenantId, "viewer@example.test", TenantRole.Viewer);

        foreach (var role in new[] { "Superadmin", "platform.superadmin", "1", "", null })
        {
            Assert.Equal(PlatformMembershipErrors.InvalidRole, (await Directory.ChangeRoleAsync(Change(owner.TenantId, viewer.MembershipId, role, "Motivo valido"), default)).Error);
        }

        Assert.Equal(PlatformTenantErrors.ReasonRequired, (await Directory.ChangeRoleAsync(Change(owner.TenantId, viewer.MembershipId, "Editor", "no"), default)).Error);
        Assert.Equal(PlatformUserErrors.LastOwner, (await Directory.ChangeRoleAsync(Change(owner.TenantId, ownerMembership, "Admin", "Bajar al unico owner"), default)).Error);
        Assert.Equal(PlatformMembershipErrors.RoleUnchanged, (await Directory.ChangeRoleAsync(Change(owner.TenantId, viewer.MembershipId, "Viewer", "Mismo rol"), default)).Error);
        Assert.Equal(PlatformMembershipErrors.MembershipInactive, (await Directory.ChangeRoleAsync(Change(owner.TenantId, inactive.MembershipId, "Editor", "Esta inactiva"), default)).Error);
        // The tenant in the route must own the membership.
        Assert.Equal(PlatformUserErrors.MembershipNotFound, (await Directory.ChangeRoleAsync(Change(other.TenantId, viewer.MembershipId, "Editor", "Tenant equivocado"), default)).Error);
        Assert.Equal(
            PlatformMembershipErrors.CannotTargetSelf,
            (await Directory.ChangeRoleAsync(new PlatformRoleChange(owner.TenantId, viewer.MembershipId, "Owner", "Me promuevo", viewer.UserId), default)).Error);

        // With a second owner, the first can be demoted.
        Assert.True((await Directory.ChangeRoleAsync(Change(owner.TenantId, viewer.MembershipId, "Owner", "Nuevo owner"), default)).IsSuccess);
        Assert.True((await Directory.ChangeRoleAsync(Change(owner.TenantId, ownerMembership, "Admin", "Cede la propiedad"), default)).IsSuccess);

        Assert.Equal(11, _audit.Entries.Count(entry =>
            entry.Action == PlatformAuditActions.MembershipRoleChanged && entry.Metadata!["outcome"] == "failure"));
        Assert.DoesNotContain(_audit.Entries, entry => entry.Metadata?.Values.Any(value => value.Contains('@')) == true);
    }

    [Fact]
    public async Task A_role_change_from_the_tenant_portal_also_refreshes_the_cached_state()
    {
        var owner = await RegisterAsync("Ana SAC", "ana@example.test");
        var editor = await AddMemberAsync(owner.TenantId, "editor@example.test", TenantRole.Editor);
        Assert.Equal("Editor", (await AccessState.GetAsync(editor.UserId, owner.TenantId)).Role);

        await using (var scope = _provider.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().Set(owner.TenantId);
            var identity = ActivatorUtilities.CreateInstance<IdentityService>(
                scope.ServiceProvider,
                scope.ServiceProvider.GetRequiredService<UserAccessState>());
            Assert.True((await identity.ChangeTenantRoleAsync(editor.UserId, TenantRole.Viewer, requesterIsOwner: true, default)).IsSuccess);
        }

        Assert.Equal("Viewer", (await AccessState.GetAsync(editor.UserId, owner.TenantId)).Role);
    }

    // ---- helpers ------------------------------------------------------------------------

    private IPlatformMembershipDirectory Directory => _scope.ServiceProvider.GetRequiredService<IPlatformMembershipDirectory>();

    private IIdentityService Identity => _scope.ServiceProvider.GetRequiredService<IIdentityService>();

    private UserAccessState AccessState => _scope.ServiceProvider.GetRequiredService<UserAccessState>();

    private static PlatformRoleChange Change(Guid tenantId, Guid membershipId, string? role, string reason) =>
        new(tenantId, membershipId, role, reason, Operator);

    private async Task<PlatformPage<PlatformMembershipItem>> SearchAsync(Guid tenantId, PlatformMembershipSearch search)
    {
        var result = await Directory.SearchAsync(tenantId, search, default);
        Assert.True(result.IsSuccess, result.Error?.Description);
        return result.Value!;
    }

    private sealed record Registered(Guid UserId, Guid TenantId);

    private sealed record Member(Guid UserId, Guid MembershipId);

    private async Task<Registered> RegisterAsync(string tenantName, string email)
    {
        await using var scope = _provider.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<IIdentityService>().RegisterAsync(
            new RegisterUserCommand(tenantName, "Owner", email, Password),
            default);
        Assert.True(result.IsSuccess, result.Error?.Description);
        return new Registered(result.Value!.User.Id, result.Value.User.TenantId);
    }

    private async Task<Member> AddMemberAsync(Guid tenantId, string email, TenantRole role, bool active = true)
    {
        await using var scope = _provider.CreateAsyncScope();
        var user = new BuildyUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            DisplayName = email,
            CreatedAt = DateTimeOffset.UtcNow
        };
        Assert.True((await scope.ServiceProvider.GetRequiredService<UserManager<BuildyUser>>().CreateAsync(user, Password)).Succeeded);
        return new Member(user.Id, await AddMembershipAsync(tenantId, user.Id, role, active));
    }

    private async Task<Guid> AddMembershipAsync(Guid tenantId, Guid userId, TenantRole role, bool active = true)
    {
        await using var scope = _provider.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().Set(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var membership = new TenantMembership(Guid.NewGuid(), tenantId, userId, role, DateTimeOffset.UtcNow.AddSeconds(1));
        if (!active)
        {
            membership.Deactivate();
        }

        db.TenantMemberships.Add(membership);
        await db.SaveChangesAsync();
        return membership.Id;
    }

    private sealed class TestTenantContext : ICurrentTenant, ITenantContext, ITenantContextSetter
    {
        public Guid? TenantId { get; private set; }

        bool ITenantContext.IsResolved => TenantId.HasValue;

        Guid ITenantContext.TenantId => TenantId ?? Guid.Empty;

        public void Set(Guid tenantId) => TenantId = tenantId;
    }

    /// <summary>Shared by every scope, like the real cache; honours tags.</summary>
    private sealed class TestCacheService : ICacheService
    {
        private readonly Dictionary<string, (object? Value, HashSet<string> Tags)> _entries = new(StringComparer.Ordinal);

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
            _entries[key] = (value, tags?.ToHashSet(StringComparer.Ordinal) ?? []);
            return value;
        }

        public Task RemoveAsync(string key, CancellationToken ct = default)
        {
            _entries.Remove(key);
            return Task.CompletedTask;
        }

        public Task RemoveByTagAsync(string tag, CancellationToken ct = default)
        {
            foreach (var key in _entries.Where(item => item.Value.Tags.Contains(tag)).Select(item => item.Key).ToList())
            {
                _entries.Remove(key);
            }

            return Task.CompletedTask;
        }
    }

    private sealed class NoEmailSender : IIdentityEmailSender
    {
        public Task<Result> SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success());
    }

    private sealed class RecordingAuditLogger : IAuditLogger
    {
        public List<AuditEntry> Entries { get; } = [];

        public Task LogAsync(AuditEntry entry, CancellationToken cancellationToken)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }
    }
}
