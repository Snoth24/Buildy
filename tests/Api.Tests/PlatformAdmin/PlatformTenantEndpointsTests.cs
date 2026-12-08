using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Buildy.Api.Endpoints.PlatformAdmin;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Identity.Application.PlatformAdmin;
using Buildy.Modules.Identity.Domain.Tenants;
using Buildy.Modules.Identity.Infrastructure.PlatformAdmin;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Buildy.Api.Tests.PlatformAdmin;

/// <summary>
/// SA-03: the platform tenant routes are closed to anonymous callers and to every tenant role,
/// read and status changes need distinct platform permissions, and an access token of a suspended
/// tenant is rejected on any route. The directory is faked: its behaviour is tested in Identity.
/// </summary>
public sealed class PlatformTenantEndpointsTests : IClassFixture<PlatformTenantEndpointsTests.PlatformApiFactory>
{
    internal const string Issuer = "Buildy.Platform.Tests";
    internal const string Audience = "Buildy.Platform.Tests.Api";
    internal const string SigningKey = "platform-tests-signing-key-with-more-than-32-characters";

    private static readonly Guid KnownTenant = Guid.NewGuid();
    private readonly PlatformApiFactory _factory;

    public PlatformTenantEndpointsTests(PlatformApiFactory factory)
    {
        _factory = factory;
        _factory.Directory.Reset();
        _factory.Status.Suspended.Clear();
        _factory.Access.Reset();
    }

    public static TheoryData<string, string> Routes => new()
    {
        { "GET", "/api/platform/tenants" },
        { "GET", $"/api/platform/tenants/{KnownTenant}" },
        { "POST", $"/api/platform/tenants/{KnownTenant}/suspend" },
        { "POST", $"/api/platform/tenants/{KnownTenant}/reactivate" }
    };

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Anonymous_callers_get_401(string method, string path)
    {
        var response = await SendAsync(method, path, token: null);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, _factory.Directory.Calls);
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Tenant_owners_and_admins_get_403(string method, string path)
    {
        foreach (var role in new[] { "Owner", "Admin", "Editor", "Viewer" })
        {
            var token = Token(Guid.NewGuid(), tenantId: Guid.NewGuid(), roles: [role]);
            var response = await SendAsync(method, path, token);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        Assert.Equal(0, _factory.Directory.Calls);
    }

    [Fact]
    public async Task A_permission_claim_issued_under_another_name_or_value_is_not_accepted()
    {
        var wrongType = Token(Guid.NewGuid(), extra: [new Claim("permission", PlatformAdminAuthorization.TenantsRead)]);
        var wrongValue = Token(Guid.NewGuid(), extra: [new Claim(PlatformAdminAuthorization.ClaimType, "platform.*")]);
        var asRole = Token(Guid.NewGuid(), roles: [PlatformAdminAuthorization.TenantsRead]);

        foreach (var token in new[] { wrongType, wrongValue, asRole })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync("GET", "/api/platform/tenants", token)).StatusCode);
        }
    }

    [Fact]
    public async Task Read_permission_lists_and_reads_but_cannot_change_status()
    {
        var token = Token(Guid.NewGuid(), permissions: [PlatformAdminAuthorization.TenantsRead]);

        var list = await SendAsync("GET", "/api/platform/tenants?search=Studio&status=suspended&sort=name&descending=false&page=2&pageSize=5", token);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var search = _factory.Directory.LastSearch!;
        Assert.Equal(("Studio", TenantStatus.Suspended, PlatformTenantSort.Name, false, 2, 5),
            (search.Search, search.Status, search.Sort, search.Descending, search.Page, search.PageSize));

        Assert.Equal(HttpStatusCode.OK, (await SendAsync("GET", $"/api/platform/tenants/{KnownTenant}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync("GET", $"/api/platform/tenants/{Guid.NewGuid()}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync("POST", $"/api/platform/tenants/{KnownTenant}/suspend", token)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync("GET", "/api/platform/tenants?status=deleted", token)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync("GET", "/api/platform/tenants?sort=password", token)).StatusCode);
    }

    [Fact]
    public async Task Manage_status_permission_suspends_as_the_token_subject_and_maps_errors()
    {
        var operatorId = Guid.NewGuid();
        var token = Token(operatorId, permissions: [PlatformAdminAuthorization.TenantsStatusWrite]);

        var ok = await SendAsync("POST", $"/api/platform/tenants/{KnownTenant}/suspend", token, new { reason = "Fraude confirmado" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(new PlatformTenantStatusChange(KnownTenant, "Fraude confirmado", operatorId), _factory.Directory.LastChange);

        _factory.Directory.NextError = PlatformTenantErrors.ReasonRequired;
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync("POST", $"/api/platform/tenants/{KnownTenant}/suspend", token, new { reason = "" })).StatusCode);
        _factory.Directory.NextError = PlatformTenantErrors.AlreadySuspended;
        var conflict = await SendAsync("POST", $"/api/platform/tenants/{KnownTenant}/suspend", token, new { reason = "Fraude confirmado" });
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Contains(PlatformTenantErrors.AlreadySuspended.Code, await conflict.Content.ReadAsStringAsync());
        _factory.Directory.NextError = PlatformTenantErrors.TenantNotFound;
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync("POST", $"/api/platform/tenants/{KnownTenant}/reactivate", token, new { reason = "Regularizado" })).StatusCode);

        // Status permission alone does not read the directory.
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync("GET", "/api/platform/tenants", token)).StatusCode);
    }

    [Fact]
    public async Task An_access_token_of_a_suspended_tenant_is_rejected_at_once()
    {
        var tenantId = Guid.NewGuid();
        var token = Token(Guid.NewGuid(), tenantId, roles: ["Owner"], permissions: [PlatformAdminAuthorization.TenantsRead]);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync("GET", "/api/platform/tenants", token)).StatusCode);

        _factory.Status.Suspended.Add(tenantId);

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync("GET", "/api/platform/tenants", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync("GET", "/api/sites/websites", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync("GET", "/api/users/me", token)).StatusCode);
    }

    private async Task<HttpResponseMessage> SendAsync(string method, string path, string? token, object? body = null)
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (method == "POST")
        {
            request.Content = JsonContent.Create(body ?? new { reason = "Motivo de prueba" });
        }

        return await client.SendAsync(request);
    }

    internal static string Token(
        Guid userId,
        Guid? tenantId = null,
        string[]? roles = null,
        string[]? permissions = null,
        Claim[]? extra = null)
    {
        var claims = new List<Claim> { new("sub", userId.ToString()) };
        if (tenantId is Guid tenant)
        {
            claims.Add(new Claim("tenant_id", tenant.ToString()));
        }

        claims.AddRange((roles ?? []).Select(role => new Claim(ClaimTypes.Role, role)));
        claims.AddRange((permissions ?? []).Select(permission => new Claim(PlatformAdminAuthorization.ClaimType, permission)));
        claims.AddRange(extra ?? []);

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            Subject = new ClaimsIdentity(claims),
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)),
                SecurityAlgorithms.HmacSha256)
        });
    }

    public sealed class PlatformApiFactory : WebApplicationFactory<Program>
    {
        public FakeDirectory Directory { get; } = new();

        public FakeTenantStatus Status { get; } = new();

        public FakeAccessState Access { get; } = new();

        public FakeUserDirectory Users { get; } = new();

        public FakeMembershipDirectory Memberships { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Authentication:Jwt:Issuer", Issuer);
            builder.UseSetting("Authentication:Jwt:Audience", Audience);
            builder.UseSetting("Authentication:Jwt:SigningKey", SigningKey);
            builder.UseSetting("ConnectionStrings:buildydb", "Server=localhost;Database=Buildy_Api_Test;Integrated Security=true;TrustServerCertificate=true");
            builder.UseSetting("ConnectionStrings:blobs", "UseDevelopmentStorage=true");

            builder.ConfigureTestServices(services =>
            {
                foreach (var hostedService in services
                             .Where(descriptor => descriptor.ServiceType == typeof(IHostedService) && IsBuildyService(descriptor))
                             .ToList())
                {
                    services.Remove(hostedService);
                }

                services.RemoveAll<IPlatformTenantDirectory>();
                services.AddSingleton<IPlatformTenantDirectory>(Directory);
                services.RemoveAll<ITenantStatusReader>();
                services.AddSingleton<ITenantStatusReader>(Status);
                services.RemoveAll<IUserAccessStateReader>();
                services.AddSingleton<IUserAccessStateReader>(Access);
                services.RemoveAll<IPlatformUserDirectory>();
                services.AddSingleton<IPlatformUserDirectory>(Users);
                services.RemoveAll<IPlatformMembershipDirectory>();
                services.AddSingleton<IPlatformMembershipDirectory>(Memberships);
                services.PostConfigure<HealthCheckServiceOptions>(options =>
                {
                    foreach (var registration in options.Registrations.Where(r => r.Name == "sqlserver").ToList())
                    {
                        options.Registrations.Remove(registration);
                    }
                });
            });
        }

        private static bool IsBuildyService(ServiceDescriptor descriptor)
        {
            var type = descriptor.ImplementationType
                ?? descriptor.ImplementationFactory?.Method.DeclaringType
                ?? descriptor.ImplementationInstance?.GetType();
            return type?.Namespace?.StartsWith("Buildy", StringComparison.Ordinal) == true;
        }
    }

    /// <summary>SA-04 access state: everything allowed unless a test blocks a user or revokes its sessions.</summary>
    public sealed class FakeAccessState : IUserAccessStateReader
    {
        public HashSet<Guid> Blocked { get; } = [];

        public Dictionary<Guid, DateTimeOffset> SessionsRevokedAt { get; } = [];

        public Dictionary<Guid, string> CurrentRoles { get; } = [];

        public void Reset()
        {
            Blocked.Clear();
            SessionsRevokedAt.Clear();
            CurrentRoles.Clear();
        }

        public Task<UserAccessSnapshot> GetAsync(Guid userId, Guid? tenantId, CancellationToken ct = default) =>
            Task.FromResult(new UserAccessSnapshot(
                Blocked.Contains(userId),
                SessionsRevokedAt.TryGetValue(userId, out var revokedAt) ? revokedAt : null,
                tenantId is not null && CurrentRoles.TryGetValue(userId, out var role) ? role : null));
    }

    public sealed class FakeTenantStatus : ITenantStatusReader
    {
        public HashSet<Guid> Suspended { get; } = [];

        public Task<bool> IsSuspendedAsync(Guid tenantId, CancellationToken ct = default) =>
            Task.FromResult(Suspended.Contains(tenantId));
    }

    public sealed class FakeDirectory : IPlatformTenantDirectory
    {
        public int Calls { get; private set; }

        public PlatformTenantSearch? LastSearch { get; private set; }

        public PlatformTenantStatusChange? LastChange { get; private set; }

        public Error? NextError { get; set; }

        public void Reset()
        {
            Calls = 0;
            LastSearch = null;
            LastChange = null;
            NextError = null;
        }

        public Task<Result<PlatformPage<PlatformTenantListItem>>> SearchAsync(PlatformTenantSearch search, CancellationToken ct)
        {
            Calls++;
            LastSearch = search;
            return Task.FromResult(Result<PlatformPage<PlatformTenantListItem>>.Success(
                new PlatformPage<PlatformTenantListItem>([], search.Page, search.PageSize, 0, 1)));
        }

        public Task<Result<PlatformTenantDetail>> GetAsync(Guid tenantId, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(tenantId == KnownTenant
                ? Result<PlatformTenantDetail>.Success(Detail(tenantId))
                : Result<PlatformTenantDetail>.Failure(PlatformTenantErrors.TenantNotFound));
        }

        public Task<Result<PlatformTenantDetail>> SuspendAsync(PlatformTenantStatusChange change, CancellationToken ct) =>
            Change(change);

        public Task<Result<PlatformTenantDetail>> ReactivateAsync(PlatformTenantStatusChange change, CancellationToken ct) =>
            Change(change);

        private Task<Result<PlatformTenantDetail>> Change(PlatformTenantStatusChange change)
        {
            Calls++;
            LastChange = change;
            var error = NextError;
            NextError = null;
            return Task.FromResult(error is null
                ? Result<PlatformTenantDetail>.Success(Detail(change.TenantId))
                : Result<PlatformTenantDetail>.Failure(error));
        }

        private static PlatformTenantDetail Detail(Guid tenantId) =>
            new(tenantId, "Tenant", TenantStatus.Active, DateTimeOffset.UtcNow, null, null, [], 1, 0, false, null);
    }
}
