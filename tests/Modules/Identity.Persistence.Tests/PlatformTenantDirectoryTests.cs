using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Identity.Application.Authentication;
using Buildy.Modules.Identity.Application.PlatformAdmin;
using Buildy.Modules.Identity.Domain.Tenants;
using Buildy.Modules.Identity.Infrastructure.Authentication;
using Buildy.Modules.Identity.Infrastructure.Email;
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
/// SA-03: global tenant directory (search, detail) and suspension/reactivation with its effects on
/// sign-in, refresh tokens and the cached tenant status. The platform policies are tested in Api.Tests.
/// </summary>
public sealed class PlatformTenantDirectoryTests : IAsyncLifetime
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
        services.AddScoped<TenantStatusReader>();
        services.AddScoped<ITenantStatusReader>(provider => provider.GetRequiredService<TenantStatusReader>());
        services.AddScoped<ITenantStatusCache>(provider => provider.GetRequiredService<TenantStatusReader>());
        services.AddScoped<IPlatformTenantDirectory, PlatformTenantDirectory>();

        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateAsyncScope();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _scope.DisposeAsync();
        await _provider.DisposeAsync();
    }

    // ---- directory ----------------------------------------------------------------------

    [Fact]
    public async Task Search_pages_filters_and_sorts_every_tenant_with_owner_and_member_count()
    {
        var alpha = await RegisterAsync("Alpha Studio", "alpha@example.test");
        var beta = await RegisterAsync("Beta Bakery", "beta@example.test");
        var gamma = await RegisterAsync("Gamma Studio", "gamma@example.test");
        await AddMemberAsync(alpha, "editor@example.test", TenantRole.Editor);
        await AddMemberAsync(alpha, "gone@example.test", TenantRole.Viewer, active: false);
        Assert.True((await SuspendAsync(beta, "Fraude confirmado")).IsSuccess);

        var all = await SearchAsync(new PlatformTenantSearch(null, null, PlatformTenantSort.Name, Descending: false));
        Assert.Equal(["Alpha Studio", "Beta Bakery", "Gamma Studio"], all.Items.Select(item => item.Name));
        Assert.Equal(3, all.TotalItems);
        var alphaRow = all.Items[0];
        Assert.Equal(2, alphaRow.ActiveMembers); // the inactive member is not counted
        Assert.Equal("a***@example.test", alphaRow.MaskedOwnerEmail); // masked in lists (SA-01)

        var studios = await SearchAsync(new PlatformTenantSearch("Studio", null, PlatformTenantSort.Name, Descending: true));
        Assert.Equal(["Gamma Studio", "Alpha Studio"], studios.Items.Select(item => item.Name));

        var byId = await SearchAsync(new PlatformTenantSearch(gamma.ToString(), null));
        Assert.Equal(gamma, Assert.Single(byId.Items).Id);

        var suspended = await SearchAsync(new PlatformTenantSearch(null, TenantStatus.Suspended));
        Assert.Equal(beta, Assert.Single(suspended.Items).Id);
        Assert.Equal(TenantStatus.Suspended, suspended.Items[0].Status);

        var secondPage = await SearchAsync(new PlatformTenantSearch(null, null, PlatformTenantSort.Name, false, Page: 2, PageSize: 2));
        Assert.Equal("Gamma Studio", Assert.Single(secondPage.Items).Name);
        Assert.Equal(2, secondPage.TotalPages);

        var clamped = await SearchAsync(new PlatformTenantSearch(null, null, PageSize: 10_000, Page: -3));
        Assert.Equal(PlatformTenantSearch.MaxPageSize, clamped.PageSize);
        Assert.Equal(1, clamped.Page);

        var tooLong = await Directory.SearchAsync(new PlatformTenantSearch(new string('x', 201), null), default);
        Assert.Equal(PlatformTenantErrors.InvalidSearch, tooLong.Error);
    }

    [Fact]
    public async Task Detail_shows_owners_members_status_and_reports_billing_as_not_available()
    {
        var tenant = await RegisterAsync("Detalle SAC", "owner@example.test");
        await AddMemberAsync(tenant, "second-owner@example.test", TenantRole.Owner);
        await AddMemberAsync(tenant, "old@example.test", TenantRole.Editor, active: false);

        var detail = (await Directory.GetAsync(tenant, default)).Value!;

        Assert.Equal("Detalle SAC", detail.Name);
        Assert.Equal(TenantStatus.Active, detail.Status);
        Assert.Equal(["owner@example.test", "second-owner@example.test"], detail.Owners.Select(owner => owner.Email));
        Assert.Equal(2, detail.ActiveMembers);
        Assert.Equal(1, detail.InactiveMembers);
        Assert.False(detail.SubscriptionAvailable); // Billing has not registered its reader yet
        Assert.Null(detail.Subscription);

        Assert.Equal(PlatformTenantErrors.TenantNotFound, (await Directory.GetAsync(Guid.NewGuid(), default)).Error);
    }

    // ---- suspension ---------------------------------------------------------------------

    [Fact]
    public async Task Suspension_requires_a_reason_and_an_existing_tenant_and_is_audited_either_way()
    {
        var tenant = await RegisterAsync("Motivo SAC", "motivo@example.test");

        Assert.Equal(PlatformTenantErrors.ReasonRequired, (await SuspendAsync(tenant, "  ")).Error);
        Assert.Equal(PlatformTenantErrors.ReasonRequired, (await SuspendAsync(tenant, "abc")).Error);
        Assert.Equal(PlatformTenantErrors.ReasonRequired, (await SuspendAsync(tenant, new string('x', 501))).Error);
        Assert.Equal(PlatformTenantErrors.TenantNotFound, (await SuspendAsync(Guid.NewGuid(), "Abuso de la plataforma")).Error);
        Assert.Equal(
            PlatformTenantErrors.OperatorRequired,
            (await Directory.SuspendAsync(new PlatformTenantStatusChange(tenant, "Abuso de la plataforma", Guid.Empty), default)).Error);
        Assert.Equal(TenantStatus.Active, (await Directory.GetAsync(tenant, default)).Value!.Status);

        var failures = _audit.Entries.Where(entry => entry.Action == PlatformAuditActions.TenantSuspended).ToList();
        Assert.Equal(5, failures.Count);
        Assert.All(failures, entry => Assert.Equal("failure", entry.Metadata!["outcome"]));
        Assert.Contains(failures, entry => entry.Metadata!["reason"] == PlatformTenantErrors.ReasonRequired.Code);
    }

    [Fact]
    public async Task Suspending_blocks_sign_in_and_refresh_of_that_tenant_only_and_reactivating_restores_sign_in()
    {
        var suspendedSession = await RegisterSessionAsync("Suspendida SAC", "suspendida@example.test");
        var otherSession = await RegisterSessionAsync("Activa SAC", "activa@example.test");
        var suspended = suspendedSession.User.TenantId;
        Assert.False(await StatusReader.IsSuspendedAsync(suspended)); // cached "active" before the change

        var result = await SuspendAsync(suspended, "Contracargos repetidos");

        Assert.True(result.IsSuccess, result.Error?.Description);
        Assert.Equal(TenantStatus.Suspended, result.Value!.Status);
        Assert.Equal("Contracargos repetidos", result.Value.StatusReason);
        Assert.NotNull(result.Value.StatusChangedAt);
        Assert.True(await StatusReader.IsSuspendedAsync(suspended)); // cache entry was invalidated
        Assert.False(await StatusReader.IsSuspendedAsync(otherSession.User.TenantId));

        var login = await Identity.LoginAsync(new LoginCommand("suspendida@example.test", Password, null), default);
        Assert.Equal(IdentityErrors.TenantSuspended, login.Error);
        Assert.Equal(IdentityErrors.InvalidRefreshToken, (await Identity.RefreshAsync(suspendedSession.RefreshToken, default)).Error);

        // The other tenant is untouched.
        Assert.True((await Identity.RefreshAsync(otherSession.RefreshToken, default)).IsSuccess);
        Assert.True((await Identity.LoginAsync(new LoginCommand("activa@example.test", Password, null), default)).IsSuccess);

        Assert.Equal(PlatformTenantErrors.AlreadySuspended, (await SuspendAsync(suspended, "Otra vez lo mismo")).Error);

        var reactivated = await Directory.ReactivateAsync(
            new PlatformTenantStatusChange(suspended, "Deuda regularizada", Operator), default);
        Assert.True(reactivated.IsSuccess, reactivated.Error?.Description);
        Assert.Equal(TenantStatus.Active, reactivated.Value!.Status);
        Assert.False(await StatusReader.IsSuspendedAsync(suspended));
        Assert.True((await Identity.LoginAsync(new LoginCommand("suspendida@example.test", Password, null), default)).IsSuccess);
        // Revoked at suspension: an old refresh token does not come back to life.
        Assert.Equal(IdentityErrors.InvalidRefreshToken, (await Identity.RefreshAsync(suspendedSession.RefreshToken, default)).Error);
        Assert.Equal(
            PlatformTenantErrors.AlreadyActive,
            (await Directory.ReactivateAsync(new PlatformTenantStatusChange(suspended, "Deuda regularizada", Operator), default)).Error);

        var success = Assert.Single(_audit.Entries, entry =>
            entry.Action == PlatformAuditActions.TenantSuspended && entry.Metadata!["outcome"] == "success");
        Assert.Equal(suspended.ToString(), success.ResourceId);
        Assert.Equal("Contracargos repetidos", success.Metadata!["reason"]);
        Assert.Equal("suspended; revokedRefreshTokens=1", success.Metadata["status"]);
        Assert.Contains(_audit.Entries, entry =>
            entry.Action == PlatformAuditActions.TenantReactivated && entry.Metadata!["outcome"] == "success");
        Assert.DoesNotContain(_audit.Entries, entry =>
            entry.Metadata?.Values.Any(value => value.Contains('@')) == true);
    }

    [Fact]
    public async Task A_member_of_a_suspended_and_an_active_tenant_signs_in_to_the_active_one()
    {
        var first = await RegisterAsync("Primera SAC", "multi@example.test");
        var second = await RegisterAsync("Segunda SAC", "otro-owner@example.test");
        var user = await UserManager.FindByEmailAsync("multi@example.test");
        await AddMembershipAsync(second, user!.Id, TenantRole.Editor);
        await SuspendAsync(first, "Revision de contenido");

        var login = await Identity.LoginAsync(new LoginCommand("multi@example.test", Password, null), default);
        Assert.True(login.IsSuccess, login.Error?.Description);
        Assert.Equal(second, login.Value!.User.TenantId);

        var explicitSuspended = await Identity.LoginAsync(new LoginCommand("multi@example.test", Password, first), default);
        Assert.Equal(IdentityErrors.TenantSuspended, explicitSuspended.Error);

        var wrongPassword = await Identity.LoginAsync(new LoginCommand("multi@example.test", "WrongPassword!999", first), default);
        Assert.Equal(IdentityErrors.InvalidCredentials, wrongPassword.Error); // no status leak without the password
    }

    // ---- helpers ------------------------------------------------------------------------

    private IPlatformTenantDirectory Directory => _scope.ServiceProvider.GetRequiredService<IPlatformTenantDirectory>();

    private IIdentityService Identity => _scope.ServiceProvider.GetRequiredService<IIdentityService>();

    private ITenantStatusReader StatusReader => _scope.ServiceProvider.GetRequiredService<ITenantStatusReader>();

    private UserManager<BuildyUser> UserManager => _scope.ServiceProvider.GetRequiredService<UserManager<BuildyUser>>();

    private Task<Result<PlatformTenantDetail>> SuspendAsync(Guid tenantId, string reason) =>
        Directory.SuspendAsync(new PlatformTenantStatusChange(tenantId, reason, Operator), default);

    private async Task<PlatformPage<PlatformTenantListItem>> SearchAsync(PlatformTenantSearch search)
    {
        var result = await Directory.SearchAsync(search, default);
        Assert.True(result.IsSuccess, result.Error?.Description);
        return result.Value!;
    }

    /// <summary>Registers in a fresh scope: each registration resolves its own tenant context.</summary>
    private async Task<AuthenticationSession> RegisterSessionAsync(string tenantName, string email)
    {
        await using var scope = _provider.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<IIdentityService>().RegisterAsync(
            new RegisterUserCommand(tenantName, "Owner", email, Password),
            default);
        Assert.True(result.IsSuccess, result.Error?.Description);
        return result.Value!;
    }

    private async Task<Guid> RegisterAsync(string tenantName, string email) =>
        (await RegisterSessionAsync(tenantName, email)).User.TenantId;

    private async Task AddMemberAsync(Guid tenantId, string email, TenantRole role, bool active = true)
    {
        await using var scope = _provider.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<BuildyUser>>();
        var user = new BuildyUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            DisplayName = email,
            CreatedAt = DateTimeOffset.UtcNow
        };
        Assert.True((await users.CreateAsync(user, Password)).Succeeded);
        await AddMembershipAsync(tenantId, user.Id, role, active);
    }

    private async Task AddMembershipAsync(Guid tenantId, Guid userId, TenantRole role, bool active = true)
    {
        await using var scope = _provider.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().Set(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var membership = new TenantMembership(Guid.NewGuid(), tenantId, userId, role, DateTimeOffset.UtcNow);
        if (!active)
        {
            membership.Deactivate();
        }

        db.TenantMemberships.Add(membership);
        await db.SaveChangesAsync();
    }

    private sealed class TestTenantContext : ICurrentTenant, ITenantContext, ITenantContextSetter
    {
        public Guid? TenantId { get; private set; }

        bool ITenantContext.IsResolved => TenantId.HasValue;

        Guid ITenantContext.TenantId => TenantId ?? Guid.Empty;

        public void Set(Guid tenantId) => TenantId = tenantId;
    }

    /// <summary>Shared by every scope, like the real cache; honours RemoveAsync.</summary>
    private sealed class TestCacheService : ICacheService
    {
        private readonly Dictionary<string, object?> _entries = new(StringComparer.Ordinal);

        public async Task<T> GetOrCreateAsync<T>(
            string key,
            Func<CancellationToken, ValueTask<T>> factory,
            CacheOptions? options = null,
            IEnumerable<string>? tags = null,
            CancellationToken ct = default)
        {
            if (_entries.TryGetValue(key, out var cached))
            {
                return (T)cached!;
            }

            var value = await factory(ct);
            _entries[key] = value;
            return value;
        }

        public Task RemoveAsync(string key, CancellationToken ct = default)
        {
            _entries.Remove(key);
            return Task.CompletedTask;
        }

        public Task RemoveByTagAsync(string tag, CancellationToken ct = default)
        {
            _entries.Clear();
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
