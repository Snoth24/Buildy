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
/// SA-04: global user search and detail, account lock/unlock, session revocation, access email and
/// per-membership activation, with their effects on sign-in, refresh tokens and the cached access
/// state read by the JWT validation. The platform policies are tested in Api.Tests.
/// </summary>
public sealed class PlatformUserDirectoryTests : IAsyncLifetime
{
    private const string Password = "StrongPassword!123";
    private static readonly Guid Operator = Guid.NewGuid();

    private ServiceProvider _provider = null!;
    private AsyncServiceScope _scope;
    private readonly RecordingAuditLogger _audit = new();
    private readonly FakeEmailSender _email = new();

    public Task InitializeAsync()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        var databaseName = Guid.NewGuid().ToString();
        services.AddDbContext<IdentityDbContext>(options => options.UseInMemoryDatabase(databaseName));
        services.AddIdentityCore<BuildyUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 3;
            })
            .AddEntityFrameworkStores<IdentityDbContext>()
            .AddDefaultTokenProviders();
        services.AddScoped<TestTenantContext>();
        services.AddScoped<ICurrentTenant>(provider => provider.GetRequiredService<TestTenantContext>());
        services.AddScoped<ITenantContext>(provider => provider.GetRequiredService<TestTenantContext>());
        services.AddScoped<ITenantContextSetter>(provider => provider.GetRequiredService<TestTenantContext>());
        services.AddSingleton<ICacheService, TestCacheService>();
        services.AddScoped<IIdentityService, IdentityService>();
        services.AddSingleton<IIdentityEmailSender>(_email);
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
        services.AddScoped<RefreshTokenRevoker>();
        services.AddScoped<UserAccessState>();
        services.AddScoped<IPlatformUserDirectory, PlatformUserDirectory>();

        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateAsyncScope();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _scope.DisposeAsync();
        await _provider.DisposeAsync();
    }

    // ---- search and detail --------------------------------------------------------------

    [Fact]
    public async Task Search_masks_emails_and_filters_by_email_name_id_and_lock_status()
    {
        var ana = await RegisterAsync("Ana SAC", "ana.perez@example.test", "Ana Perez");
        var luis = await RegisterAsync("Luis SAC", "luis@example.test", "Luis Gomez");
        await RegisterAsync("Otra SAC", "otra@example.test", "Otra Persona");
        await AddMembershipAsync(luis.TenantId, ana.UserId, TenantRole.Editor);
        Assert.True((await Directory.LockAsync(Change(luis.UserId, "Abuso reportado"), default)).IsSuccess);

        var byEmail = await SearchAsync(new PlatformUserSearch("ana.perez", null));
        var row = Assert.Single(byEmail.Items);
        Assert.Equal("a***@example.test", row.MaskedEmail);
        Assert.Equal(2, row.ActiveMemberships);
        Assert.Equal(PlatformUserStatus.Active, row.Status);

        Assert.Equal(luis.UserId, Assert.Single((await SearchAsync(new PlatformUserSearch("Gomez", null))).Items).Id);
        Assert.Equal(ana.UserId, Assert.Single((await SearchAsync(new PlatformUserSearch(ana.UserId.ToString(), null))).Items).Id);

        var locked = await SearchAsync(new PlatformUserSearch(null, PlatformUserStatus.Locked));
        Assert.Equal(luis.UserId, Assert.Single(locked.Items).Id);
        Assert.Equal(2, (await SearchAsync(new PlatformUserSearch(null, PlatformUserStatus.Active))).TotalItems);

        var page = await SearchAsync(new PlatformUserSearch(null, null, PlatformUserSort.Email, false, Page: 2, PageSize: 2));
        Assert.Equal("o***@example.test", Assert.Single(page.Items).MaskedEmail);
        Assert.DoesNotContain(page.Items, item => item.MaskedEmail!.Contains("otra"));
    }

    [Fact]
    public async Task Detail_shows_the_full_email_and_every_membership_and_is_audited()
    {
        var ana = await RegisterAsync("Ana SAC", "ana@example.test");
        var other = await RegisterAsync("Bodega SAC", "bodega@example.test");
        await AddMembershipAsync(other.TenantId, ana.UserId, TenantRole.Viewer, active: false);

        var detail = (await Directory.GetAsync(ana.UserId, Operator, default)).Value!;

        Assert.Equal("ana@example.test", detail.Email);
        Assert.Equal(PlatformUserStatus.Active, detail.Status);
        Assert.Equal(1, detail.ActiveSessions);
        Assert.Collection(
            detail.Memberships,
            first => Assert.Equal(("Ana SAC", TenantRole.Owner, true), (first.TenantName, first.Role, first.IsActive)),
            second => Assert.Equal(("Bodega SAC", TenantRole.Viewer, false), (second.TenantName, second.Role, second.IsActive)));
        Assert.Contains(_audit.Entries, entry =>
            entry.Action == PlatformAuditActions.UserViewed && entry.ResourceId == ana.UserId.ToString());

        Assert.Equal(PlatformUserErrors.UserNotFound, (await Directory.GetAsync(Guid.NewGuid(), Operator, default)).Error);
    }

    // ---- account: lock, unlock, sessions ------------------------------------------------

    [Fact]
    public async Task Locking_ends_every_session_in_every_tenant_and_unlocking_allows_sign_in_again()
    {
        var ana = await RegisterAsync("Ana SAC", "ana@example.test");
        var other = await RegisterAsync("Bodega SAC", "bodega@example.test");
        await AddMembershipAsync(other.TenantId, ana.UserId, TenantRole.Editor);
        var secondTenantSession = (await Identity.LoginAsync(new LoginCommand("ana@example.test", Password, other.TenantId), default)).Value!;

        Assert.Equal(PlatformTenantErrors.ReasonRequired, (await Directory.LockAsync(Change(ana.UserId, ""), default)).Error);
        Assert.Equal(PlatformUserErrors.CannotTargetSelf, (await Directory.LockAsync(new PlatformUserChange(ana.UserId, "Prueba propia", ana.UserId), default)).Error);
        var locked = await Directory.LockAsync(Change(ana.UserId, "Cuenta comprometida"), default);

        Assert.True(locked.IsSuccess, locked.Error?.Description);
        Assert.Equal(PlatformUserStatus.Locked, locked.Value!.Status);
        Assert.Equal(0, locked.Value.ActiveSessions);
        Assert.Equal(IdentityErrors.InvalidCredentials, (await Identity.LoginAsync(new LoginCommand("ana@example.test", Password, null), default)).Error);
        Assert.True((await Identity.RefreshAsync(ana.RefreshToken, default)).IsFailure);
        Assert.True((await Identity.RefreshAsync(secondTenantSession.RefreshToken, default)).IsFailure);
        Assert.True((await AccessState.GetAsync(ana.UserId, ana.TenantId)).Blocked);
        Assert.True((await AccessState.GetAsync(ana.UserId, null)).Blocked); // platform tokens carry no tenant
        Assert.False((await AccessState.GetAsync(other.UserId, other.TenantId)).Blocked);
        Assert.Equal(PlatformUserErrors.AlreadyLocked, (await Directory.LockAsync(Change(ana.UserId, "Otra vez"), default)).Error);
        Assert.Equal(PlatformUserErrors.UserLocked, (await Directory.SendAccessEmailAsync(Change(ana.UserId, "Reenviar acceso"), default)).Error);

        var unlocked = await Directory.UnlockAsync(Change(ana.UserId, "Identidad verificada"), default);
        Assert.True(unlocked.IsSuccess, unlocked.Error?.Description);
        Assert.False((await AccessState.GetAsync(ana.UserId, ana.TenantId)).Blocked); // cache invalidated
        Assert.True((await Identity.LoginAsync(new LoginCommand("ana@example.test", Password, null), default)).IsSuccess);
        Assert.Equal(PlatformUserErrors.NotLocked, (await Directory.UnlockAsync(Change(ana.UserId, "Sin bloqueo"), default)).Error);

        var success = Assert.Single(_audit.Entries, entry =>
            entry.Action == PlatformAuditActions.UserLocked && entry.Metadata!["outcome"] == "success");
        Assert.Equal("locked; revokedRefreshTokens=2", success.Metadata!["status"]);
        Assert.Equal(3, _audit.Entries.Count(entry =>
            entry.Action == PlatformAuditActions.UserLocked && entry.Metadata!["outcome"] == "failure"));
        Assert.DoesNotContain(_audit.Entries, entry => entry.Metadata?.Values.Any(value => value.Contains('@')) == true);
    }

    [Fact]
    public async Task Unlock_also_clears_a_lockout_after_failed_sign_ins_which_never_ends_sessions()
    {
        var ana = await RegisterAsync("Ana SAC", "ana@example.test");
        for (var attempt = 0; attempt < 3; attempt++)
        {
            await Identity.LoginAsync(new LoginCommand("ana@example.test", "WrongPassword!999", null), default);
        }

        Assert.Equal(IdentityErrors.InvalidCredentials, (await Identity.LoginAsync(new LoginCommand("ana@example.test", Password, null), default)).Error);
        var detail = (await Directory.GetAsync(ana.UserId, Operator, default)).Value!;
        Assert.Equal(PlatformUserStatus.Active, detail.Status);
        Assert.NotNull(detail.LockedOutUntil);
        Assert.False((await AccessState.GetAsync(ana.UserId, ana.TenantId)).Blocked); // guessing passwords cannot log anyone out

        Assert.True((await Directory.UnlockAsync(Change(ana.UserId, "Olvido su clave"), default)).IsSuccess);
        Assert.True((await Identity.LoginAsync(new LoginCommand("ana@example.test", Password, null), default)).IsSuccess);
    }

    [Fact]
    public async Task Revoking_sessions_rejects_older_tokens_but_lets_the_user_sign_in_again()
    {
        var ana = await RegisterAsync("Ana SAC", "ana@example.test");
        var before = DateTimeOffset.UtcNow.AddSeconds(-5);

        var revoked = await Directory.RevokeSessionsAsync(Change(ana.UserId, "Dispositivo perdido"), default);

        Assert.True(revoked.IsSuccess, revoked.Error?.Description);
        var revokedAt = revoked.Value!.SessionsRevokedAt!.Value;
        Assert.Equal(0, revokedAt.Millisecond);
        Assert.True(revokedAt > DateTimeOffset.UtcNow.AddSeconds(-1));
        Assert.True((await Identity.RefreshAsync(ana.RefreshToken, default)).IsFailure);

        var access = await AccessState.GetAsync(ana.UserId, ana.TenantId);
        Assert.False(access.Blocked);
        Assert.True(access.Rejects(before));
        Assert.True(access.Rejects(revokedAt.AddSeconds(-1))); // same second as the revocation
        Assert.False(access.Rejects(revokedAt));
        Assert.True((await Identity.LoginAsync(new LoginCommand("ana@example.test", Password, null), default)).IsSuccess);
    }

    // ---- memberships --------------------------------------------------------------------

    [Fact]
    public async Task Deactivating_a_membership_affects_only_that_tenant_and_keeps_the_last_owner()
    {
        var ana = await RegisterAsync("Ana SAC", "ana@example.test");
        var other = await RegisterAsync("Bodega SAC", "bodega@example.test");
        var membership = await AddMembershipAsync(other.TenantId, ana.UserId, TenantRole.Editor);
        var inOther = (await Identity.LoginAsync(new LoginCommand("ana@example.test", Password, other.TenantId), default)).Value!;

        var deactivated = await Directory.SetMembershipActiveAsync(
            new PlatformMembershipChange(ana.UserId, membership, Active: false, "Ya no trabaja ahi", Operator), default);

        Assert.True(deactivated.IsSuccess, deactivated.Error?.Description);
        Assert.False(deactivated.Value!.Memberships.Single(item => item.MembershipId == membership).IsActive);
        Assert.Equal(IdentityErrors.InvalidCredentials, (await Identity.LoginAsync(new LoginCommand("ana@example.test", Password, other.TenantId), default)).Error);
        Assert.True((await Identity.RefreshAsync(inOther.RefreshToken, default)).IsFailure);
        Assert.True((await AccessState.GetAsync(ana.UserId, other.TenantId)).Blocked);
        // Her own tenant is untouched.
        Assert.False((await AccessState.GetAsync(ana.UserId, ana.TenantId)).Blocked);
        Assert.True((await Identity.RefreshAsync(ana.RefreshToken, default)).IsSuccess);

        Assert.Equal(
            PlatformUserErrors.MembershipAlreadyInactive,
            (await Directory.SetMembershipActiveAsync(new PlatformMembershipChange(ana.UserId, membership, false, "Otra vez", Operator), default)).Error);
        var activated = await Directory.SetMembershipActiveAsync(
            new PlatformMembershipChange(ana.UserId, membership, Active: true, "Volvio al equipo", Operator), default);
        Assert.True(activated.IsSuccess, activated.Error?.Description);
        Assert.True((await Identity.LoginAsync(new LoginCommand("ana@example.test", Password, other.TenantId), default)).IsSuccess);

        // Ana is the only owner of her tenant.
        var ownMembership = activated.Value!.Memberships.Single(item => item.TenantId == ana.TenantId).MembershipId;
        Assert.Equal(
            PlatformUserErrors.LastOwner,
            (await Directory.SetMembershipActiveAsync(new PlatformMembershipChange(ana.UserId, ownMembership, false, "Dejar sin owner", Operator), default)).Error);
        // A membership must belong to the user named in the route.
        Assert.Equal(
            PlatformUserErrors.MembershipNotFound,
            (await Directory.SetMembershipActiveAsync(new PlatformMembershipChange(other.UserId, membership, false, "Usuario equivocado", Operator), default)).Error);
    }

    // ---- access email -------------------------------------------------------------------

    [Fact]
    public async Task Access_email_reuses_the_recovery_flow_and_reports_delivery_failures()
    {
        var ana = await RegisterAsync("Ana SAC", "ana@example.test");

        Assert.True((await Directory.SendAccessEmailAsync(Change(ana.UserId, "Pidio acceso"), default)).IsSuccess);
        Assert.Equal("ana@example.test", _email.LastRecipient);
        Assert.False(string.IsNullOrEmpty(_email.LastToken));

        _email.Fail = true;
        Assert.Equal(
            PlatformUserErrors.EmailDeliveryUnavailable,
            (await Directory.SendAccessEmailAsync(Change(ana.UserId, "Pidio acceso"), default)).Error);
        Assert.Equal(PlatformUserErrors.UserNotFound, (await Directory.SendAccessEmailAsync(Change(Guid.NewGuid(), "Pidio acceso"), default)).Error);
        Assert.Contains(_audit.Entries, entry =>
            entry.Action == PlatformAuditActions.UserAccessEmailSent &&
            entry.Metadata!["reason"] == PlatformUserErrors.EmailDeliveryUnavailable.Code);
    }

    // ---- helpers ------------------------------------------------------------------------

    private IPlatformUserDirectory Directory => _scope.ServiceProvider.GetRequiredService<IPlatformUserDirectory>();

    private IIdentityService Identity => _scope.ServiceProvider.GetRequiredService<IIdentityService>();

    private UserAccessState AccessState => _scope.ServiceProvider.GetRequiredService<UserAccessState>();

    private static PlatformUserChange Change(Guid userId, string reason) => new(userId, reason, Operator);

    private async Task<PlatformPage<PlatformUserListItem>> SearchAsync(PlatformUserSearch search)
    {
        var result = await Directory.SearchAsync(search, default);
        Assert.True(result.IsSuccess, result.Error?.Description);
        return result.Value!;
    }

    private sealed record Registered(Guid UserId, Guid TenantId, string RefreshToken);

    /// <summary>Registers in a fresh scope: each registration resolves its own tenant context.</summary>
    private async Task<Registered> RegisterAsync(string tenantName, string email, string displayName = "Owner")
    {
        await using var scope = _provider.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<IIdentityService>().RegisterAsync(
            new RegisterUserCommand(tenantName, displayName, email, Password),
            default);
        Assert.True(result.IsSuccess, result.Error?.Description);
        return new Registered(result.Value!.User.Id, result.Value.User.TenantId, result.Value.RefreshToken);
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

    private sealed class FakeEmailSender : IIdentityEmailSender
    {
        public bool Fail { get; set; }

        public string? LastRecipient { get; private set; }

        public string? LastToken { get; private set; }

        public Task<Result> SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken)
        {
            if (Fail)
            {
                return Task.FromResult(Result.Failure(IdentityErrors.EmailDeliveryUnavailable));
            }

            LastRecipient = email;
            LastToken = token;
            return Task.FromResult(Result.Success());
        }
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
