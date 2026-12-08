using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Buildy.Api.Endpoints.PlatformAdmin;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Identity.Application.PlatformAdmin;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;
using static Buildy.Api.Tests.PlatformAdmin.PlatformTenantEndpointsTests;

namespace Buildy.Api.Tests.PlatformAdmin;

/// <summary>
/// SA-04: the platform user routes are closed to anonymous callers and to every tenant role; reading
/// and support actions need distinct platform permissions; and the JWT validation rejects tokens of a
/// locked account or issued before its sessions were revoked. The directory is faked: its behaviour is
/// tested in Identity.
/// </summary>
public sealed class PlatformUserEndpointsTests : IClassFixture<PlatformApiFactory>
{
    private static readonly Guid User = Guid.NewGuid();
    private static readonly Guid Membership = Guid.NewGuid();
    private readonly PlatformApiFactory _factory;

    public PlatformUserEndpointsTests(PlatformApiFactory factory)
    {
        _factory = factory;
        FakeUserDirectory.KnownUserId = User;
        _factory.Users.Reset();
        _factory.Access.Reset();
        _factory.Status.Suspended.Clear();
    }

    public static TheoryData<string, string> Routes => new()
    {
        { "GET", "/api/platform/users" },
        { "GET", $"/api/platform/users/{User}" },
        { "POST", $"/api/platform/users/{User}/lock" },
        { "POST", $"/api/platform/users/{User}/unlock" },
        { "POST", $"/api/platform/users/{User}/sessions/revoke" },
        { "POST", $"/api/platform/users/{User}/access-email" },
        { "POST", $"/api/platform/users/{User}/memberships/{Membership}/deactivate" },
        { "POST", $"/api/platform/users/{User}/memberships/{Membership}/activate" }
    };

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Anonymous_callers_get_401_and_tenant_roles_get_403(string method, string path)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(method, path, token: null)).StatusCode);
        foreach (var role in new[] { "Owner", "Admin", "Editor", "Viewer" })
        {
            var token = Token(Guid.NewGuid(), Guid.NewGuid(), roles: [role]);
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(method, path, token)).StatusCode);
        }

        // Tenant user-management permission is not a platform permission.
        var tenantAdmin = Token(Guid.NewGuid(), Guid.NewGuid(), roles: ["Owner"], permissions: ["users.manage"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(method, path, tenantAdmin)).StatusCode);
        Assert.Equal(0, _factory.Users.Calls);
    }

    [Fact]
    public async Task Read_permission_searches_and_reads_but_cannot_act()
    {
        var operatorId = Guid.NewGuid();
        var token = Token(operatorId, permissions: [PlatformAdminAuthorization.UsersRead]);

        Assert.Equal(HttpStatusCode.OK, (await SendAsync("GET", "/api/platform/users?search=ana&status=locked&sort=email&descending=false&page=3&pageSize=10", token)).StatusCode);
        var search = _factory.Users.LastSearch!;
        Assert.Equal(("ana", PlatformUserStatus.Locked, PlatformUserSort.Email, false, 3, 10),
            (search.Search, search.Status, search.Sort, search.Descending, search.Page, search.PageSize));
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync("GET", "/api/platform/users?status=deleted", token)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await SendAsync("GET", $"/api/platform/users/{User}", token)).StatusCode);
        Assert.Equal(operatorId, _factory.Users.LastOperator); // the detail read is audited with the operator
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync("GET", $"/api/platform/users/{Guid.NewGuid()}", token)).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync("POST", $"/api/platform/users/{User}/lock", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync("POST", $"/api/platform/users/{User}/memberships/{Membership}/deactivate", token)).StatusCode);
    }

    [Fact]
    public async Task Support_permission_acts_as_the_token_subject_and_maps_errors()
    {
        var operatorId = Guid.NewGuid();
        var token = Token(operatorId, permissions: [PlatformAdminAuthorization.UsersSupport]);

        Assert.Equal(HttpStatusCode.OK, (await SendAsync("POST", $"/api/platform/users/{User}/lock", token, "Cuenta comprometida")).StatusCode);
        Assert.Equal(new PlatformUserChange(User, "Cuenta comprometida", operatorId), _factory.Users.LastChange);

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync("POST", $"/api/platform/users/{User}/access-email", token)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await SendAsync("POST", $"/api/platform/users/{User}/memberships/{Membership}/deactivate", token, "Ya no trabaja ahi")).StatusCode);
        Assert.Equal(new PlatformMembershipChange(User, Membership, false, "Ya no trabaja ahi", operatorId), _factory.Users.LastMembershipChange);

        foreach (var (error, status) in new (Error, HttpStatusCode)[]
                 {
                     (PlatformTenantErrors.ReasonRequired, HttpStatusCode.BadRequest),
                     (PlatformUserErrors.UserNotFound, HttpStatusCode.NotFound),
                     (PlatformUserErrors.AlreadyLocked, HttpStatusCode.Conflict),
                     (PlatformUserErrors.CannotTargetSelf, HttpStatusCode.Conflict)
                 })
        {
            _factory.Users.NextError = error;
            var response = await SendAsync("POST", $"/api/platform/users/{User}/lock", token);
            Assert.Equal(status, response.StatusCode);
            Assert.Contains(error.Code, await response.Content.ReadAsStringAsync());
        }

        _factory.Users.NextError = PlatformUserErrors.LastOwner;
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync("POST", $"/api/platform/users/{User}/memberships/{Membership}/deactivate", token)).StatusCode);
        _factory.Users.NextError = PlatformUserErrors.EmailDeliveryUnavailable;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await SendAsync("POST", $"/api/platform/users/{User}/access-email", token)).StatusCode);

        // Support alone cannot read the directory.
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync("GET", "/api/platform/users", token)).StatusCode);
    }

    [Fact]
    public async Task Tokens_of_a_locked_account_or_issued_before_a_session_revocation_are_rejected()
    {
        var userId = Guid.NewGuid();
        var token = Token(userId, Guid.NewGuid(), roles: ["Owner"], permissions: [PlatformAdminAuthorization.UsersRead]);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync("GET", "/api/platform/users", token)).StatusCode);

        _factory.Access.SessionsRevokedAt[userId] = DateTimeOffset.UtcNow.AddHours(-1); // older revocation
        Assert.Equal(HttpStatusCode.OK, (await SendAsync("GET", "/api/platform/users", token)).StatusCode);

        _factory.Access.SessionsRevokedAt[userId] = DateTimeOffset.UtcNow.AddMinutes(1); // revoked after issue
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync("GET", "/api/platform/users", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync("GET", "/api/users/me", token)).StatusCode);

        _factory.Access.Reset();
        _factory.Access.Blocked.Add(userId);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync("GET", "/api/platform/users", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync("GET", "/api/sites/websites", token)).StatusCode);
    }

    private async Task<HttpResponseMessage> SendAsync(string method, string path, string? token, string reason = "Motivo de prueba")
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
            request.Content = JsonContent.Create(new { reason });
        }

        return await client.SendAsync(request);
    }
}

/// <summary>Records what the endpoints pass to the directory; returns <see cref="NextError"/> once.</summary>
public sealed class FakeUserDirectory : IPlatformUserDirectory
{
    public int Calls { get; private set; }

    public PlatformUserSearch? LastSearch { get; private set; }

    public Guid? LastOperator { get; private set; }

    public PlatformUserChange? LastChange { get; private set; }

    public PlatformMembershipChange? LastMembershipChange { get; private set; }

    public Error? NextError { get; set; }

    public void Reset()
    {
        Calls = 0;
        LastSearch = null;
        LastOperator = null;
        LastChange = null;
        LastMembershipChange = null;
        NextError = null;
    }

    public Task<Result<PlatformPage<PlatformUserListItem>>> SearchAsync(PlatformUserSearch search, CancellationToken ct)
    {
        Calls++;
        LastSearch = search;
        return Task.FromResult(Result<PlatformPage<PlatformUserListItem>>.Success(
            new PlatformPage<PlatformUserListItem>([], search.Page, search.PageSize, 0, 1)));
    }

    public Task<Result<PlatformUserDetail>> GetAsync(Guid userId, Guid operatorUserId, CancellationToken ct)
    {
        Calls++;
        LastOperator = operatorUserId;
        return Task.FromResult(userId == KnownUserId
            ? Result<PlatformUserDetail>.Success(Detail(userId))
            : Result<PlatformUserDetail>.Failure(PlatformUserErrors.UserNotFound));
    }

    public Task<Result<PlatformUserDetail>> LockAsync(PlatformUserChange change, CancellationToken ct) => Account(change);

    public Task<Result<PlatformUserDetail>> UnlockAsync(PlatformUserChange change, CancellationToken ct) => Account(change);

    public Task<Result<PlatformUserDetail>> RevokeSessionsAsync(PlatformUserChange change, CancellationToken ct) => Account(change);

    public Task<Result> SendAccessEmailAsync(PlatformUserChange change, CancellationToken ct)
    {
        Calls++;
        LastChange = change;
        var error = TakeError();
        return Task.FromResult(error is null ? Result.Success() : Result.Failure(error));
    }

    public Task<Result<PlatformUserDetail>> SetMembershipActiveAsync(PlatformMembershipChange change, CancellationToken ct)
    {
        Calls++;
        LastMembershipChange = change;
        return Task.FromResult(Outcome(change.UserId));
    }

    /// <summary>The user id that <see cref="GetAsync"/> knows (the tests use the route's user).</summary>
    internal static Guid KnownUserId { get; set; }

    private Task<Result<PlatformUserDetail>> Account(PlatformUserChange change)
    {
        Calls++;
        LastChange = change;
        return Task.FromResult(Outcome(change.UserId));
    }

    private Result<PlatformUserDetail> Outcome(Guid userId)
    {
        var error = TakeError();
        return error is null
            ? Result<PlatformUserDetail>.Success(Detail(userId))
            : Result<PlatformUserDetail>.Failure(error);
    }

    private Error? TakeError()
    {
        var error = NextError;
        NextError = null;
        return error;
    }

    private static PlatformUserDetail Detail(Guid userId) =>
        new(userId, "Ana", "ana@example.com", true, PlatformUserStatus.Active, DateTimeOffset.UtcNow, null, null, null, 0, []);
}
