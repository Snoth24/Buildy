using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Buildy.Api.Endpoints.PlatformAdmin;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Identity.Application.PlatformAdmin;
using Buildy.Modules.Identity.Domain.Tenants;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;
using static Buildy.Api.Tests.PlatformAdmin.PlatformTenantEndpointsTests;

namespace Buildy.Api.Tests.PlatformAdmin;

/// <summary>
/// SA-05: the role routes are closed to anonymous callers and to every tenant role (tenant Owners
/// cannot assign roles through the platform API); reading and changing roles need distinct platform
/// permissions; and a tenant token whose role no longer matches the membership is rejected.
/// The directory is faked: its behaviour is tested in Identity.
/// </summary>
public sealed class PlatformMembershipEndpointsTests : IClassFixture<PlatformApiFactory>
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Membership = Guid.NewGuid();
    private readonly PlatformApiFactory _factory;

    public PlatformMembershipEndpointsTests(PlatformApiFactory factory)
    {
        _factory = factory;
        FakeMembershipDirectory.KnownTenant = Tenant;
        _factory.Memberships.Reset();
        _factory.Access.Reset();
        _factory.Status.Suspended.Clear();
    }

    public static TheoryData<string, string> Routes => new()
    {
        { "GET", "/api/platform/roles" },
        { "GET", $"/api/platform/tenants/{Tenant}/memberships" },
        { "PUT", $"/api/platform/tenants/{Tenant}/memberships/{Membership}/role" }
    };

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Anonymous_callers_get_401_and_tenant_roles_get_403(string method, string path)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(method, path, token: null)).StatusCode);
        foreach (var role in new[] { "Owner", "Admin", "Editor", "Viewer" })
        {
            // Even a token of the very tenant in the route: tenant roles never reach platform routes.
            var token = Token(Guid.NewGuid(), Tenant, roles: [role]);
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(method, path, token)).StatusCode);
        }

        Assert.Equal(0, _factory.Memberships.Calls);
    }

    [Fact]
    public async Task Read_permission_lists_roles_and_memberships_but_cannot_change_a_role()
    {
        var token = Token(Guid.NewGuid(), permissions: [PlatformAdminAuthorization.MembershipsRead]);

        var roles = await SendAsync("GET", "/api/platform/roles", token);
        Assert.Equal(HttpStatusCode.OK, roles.StatusCode);
        Assert.Contains("\"Owner\"", await roles.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, (await SendAsync("GET", $"/api/platform/tenants/{Tenant}/memberships?role=editor&active=true&page=2&pageSize=5", token)).StatusCode);
        Assert.Equal((Tenant, TenantRole.Editor, (bool?)true, 2, 5), _factory.Memberships.LastSearch);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync("GET", $"/api/platform/tenants/{Tenant}/memberships?role=superadmin", token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync("GET", $"/api/platform/tenants/{Guid.NewGuid()}/memberships", token)).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync("PUT", $"/api/platform/tenants/{Tenant}/memberships/{Membership}/role", token)).StatusCode);
    }

    [Fact]
    public async Task Roles_write_changes_one_explicit_membership_as_the_token_subject_and_maps_errors()
    {
        var operatorId = Guid.NewGuid();
        var token = Token(operatorId, permissions: [PlatformAdminAuthorization.MembershipsRolesWrite]);

        var ok = await SendAsync("PUT", $"/api/platform/tenants/{Tenant}/memberships/{Membership}/role", token, "Admin", "Ahora administra el sitio");
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(new PlatformRoleChange(Tenant, Membership, "Admin", "Ahora administra el sitio", operatorId), _factory.Memberships.LastChange);

        foreach (var (error, status) in new (Error, HttpStatusCode)[]
                 {
                     (PlatformMembershipErrors.InvalidRole, HttpStatusCode.BadRequest),
                     (PlatformTenantErrors.ReasonRequired, HttpStatusCode.BadRequest),
                     (PlatformUserErrors.MembershipNotFound, HttpStatusCode.NotFound),
                     (PlatformUserErrors.LastOwner, HttpStatusCode.Conflict),
                     (PlatformMembershipErrors.RoleUnchanged, HttpStatusCode.Conflict),
                     (PlatformMembershipErrors.MembershipInactive, HttpStatusCode.Conflict),
                     (PlatformMembershipErrors.CannotTargetSelf, HttpStatusCode.Conflict)
                 })
        {
            _factory.Memberships.NextError = error;
            var response = await SendAsync("PUT", $"/api/platform/tenants/{Tenant}/memberships/{Membership}/role", token, "Admin");
            Assert.Equal(status, response.StatusCode);
            Assert.Contains(error.Code, await response.Content.ReadAsStringAsync());
        }

        // Changing roles does not imply reading the tenant's memberships.
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync("GET", $"/api/platform/tenants/{Tenant}/memberships", token)).StatusCode);
    }

    [Fact]
    public async Task A_tenant_token_whose_role_changed_is_rejected_until_it_is_refreshed()
    {
        var userId = Guid.NewGuid();
        var editorToken = Token(userId, Guid.NewGuid(), roles: ["Editor"], permissions: [PlatformAdminAuthorization.MembershipsRead]);
        _factory.Access.CurrentRoles[userId] = "Editor";
        Assert.Equal(HttpStatusCode.OK, (await SendAsync("GET", "/api/platform/roles", editorToken)).StatusCode);

        _factory.Access.CurrentRoles[userId] = "Admin"; // promoted (or demoted) by an operator
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync("GET", "/api/platform/roles", editorToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync("GET", "/api/users/me", editorToken)).StatusCode);

        var refreshedToken = Token(userId, Guid.NewGuid(), roles: ["Admin"], permissions: [PlatformAdminAuthorization.MembershipsRead]);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync("GET", "/api/platform/roles", refreshedToken)).StatusCode);

        // Platform tokens carry no tenant, so no tenant role is compared.
        var platformToken = Token(userId, permissions: [PlatformAdminAuthorization.MembershipsRead]);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync("GET", "/api/platform/roles", platformToken)).StatusCode);
    }

    private async Task<HttpResponseMessage> SendAsync(
        string method,
        string path,
        string? token,
        string role = "Editor",
        string reason = "Motivo de prueba")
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

        if (method == "PUT")
        {
            request.Content = JsonContent.Create(new { role, reason });
        }

        return await client.SendAsync(request);
    }
}

/// <summary>Records what the endpoints pass to the directory; returns <see cref="NextError"/> once.</summary>
public sealed class FakeMembershipDirectory : IPlatformMembershipDirectory
{
    public int Calls { get; private set; }

    public (Guid TenantId, TenantRole? Role, bool? IsActive, int Page, int PageSize)? LastSearch { get; private set; }

    public PlatformRoleChange? LastChange { get; private set; }

    public Error? NextError { get; set; }

    /// <summary>The tenant that <see cref="SearchAsync"/> knows.</summary>
    public static Guid KnownTenant { get; set; }

    public void Reset()
    {
        Calls = 0;
        LastSearch = null;
        LastChange = null;
        NextError = null;
    }

    public IReadOnlyList<PlatformRoleDefinition> GetRoles()
    {
        Calls++;
        return [new PlatformRoleDefinition(TenantRole.Owner, ["sites.read"])];
    }

    public Task<Result<PlatformPage<PlatformMembershipItem>>> SearchAsync(
        Guid tenantId,
        PlatformMembershipSearch search,
        CancellationToken ct)
    {
        Calls++;
        LastSearch = (tenantId, search.Role, search.IsActive, search.Page, search.PageSize);
        return Task.FromResult(tenantId == KnownTenant
            ? Result<PlatformPage<PlatformMembershipItem>>.Success(new PlatformPage<PlatformMembershipItem>([], search.Page, search.PageSize, 0, 1))
            : Result<PlatformPage<PlatformMembershipItem>>.Failure(PlatformTenantErrors.TenantNotFound));
    }

    public Task<Result<PlatformRoleChangeResult>> ChangeRoleAsync(PlatformRoleChange change, CancellationToken ct)
    {
        Calls++;
        LastChange = change;
        var error = NextError;
        NextError = null;
        return Task.FromResult(error is null
            ? Result<PlatformRoleChangeResult>.Success(new PlatformRoleChangeResult(
                new PlatformMembershipItem(change.MembershipId, change.TenantId, Guid.NewGuid(), "Ana", "a***@example.com",
                    TenantRole.Admin, true, DateTimeOffset.UtcNow, ["sites.read"]),
                TenantRole.Editor,
                ["users.manage"],
                []))
            : Result<PlatformRoleChangeResult>.Failure(error));
    }
}
