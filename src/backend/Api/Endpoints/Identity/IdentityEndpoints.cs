using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.Infrastructure.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Api.Endpoints.Sites;
using Buildy.Modules.Identity.Application.Authentication;
using Buildy.Modules.Identity.Domain.Tenants;
using Buildy.Modules.Identity.Infrastructure.Authentication;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Mvc;

namespace Buildy.Api.Endpoints.Identity;

public static class IdentityEndpoints
{
    private const string RefreshCookieName = "buildy.refresh";

    public static IServiceCollection AddIdentityEndpointServices(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy("identity-register", context => CreateRateLimit(context, 3, TimeSpan.FromMinutes(1)));
            options.AddPolicy("identity-login", context => CreateRateLimit(context, 5, TimeSpan.FromMinutes(1)));
            options.AddPolicy("platform-login", context => CreateRateLimit(context, 5, TimeSpan.FromMinutes(1)));
            options.AddPolicy("identity-password-reset", context => CreateRateLimit(context, 2, TimeSpan.FromHours(1)));
            options.AddPolicy("sites-public-leads", context => CreateRateLimit(context, 10, TimeSpan.FromMinutes(1)));

            // Anonymous public site, per client IP (Sites:PublicRequestsPerMinute). Its own OnRejected
            // adds Retry-After and no-store, so CDNs never cache a 429.
            options.AddPolicy<string, PublicSiteRateLimitPolicy>(PublicSiteRateLimitPolicy.PolicyName);

            // The other policies: tell the client when to retry (fixed windows report it).
            options.OnRejected = (context, _) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                }

                return ValueTask.CompletedTask;
            };
        });

        services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

        return services;
    }

    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var auth = endpoints.MapGroup("/api/auth").WithTags("Identity");

        auth.MapPost("/register", async Task<Results<Created<AuthenticationResponse>, Conflict<ProblemDetails>, BadRequest<ProblemDetails>>> (
            RegisterRequest request,
            IIdentityService identity,
            HttpContext httpContext,
            IHostEnvironment environment,
            CancellationToken cancellationToken) =>
        {
            var result = await identity.RegisterAsync(
                new RegisterUserCommand(request.TenantName, request.DisplayName, request.Email, request.Password),
                cancellationToken);

            if (result.IsFailure)
            {
                return result.Error == IdentityErrors.EmailAlreadyRegistered
                    ? TypedResults.Conflict(ToProblem(result.Error))
                    : TypedResults.BadRequest(ToProblem(result.Error!));
            }

            SetRefreshCookie(httpContext, result.Value!, environment);
            return TypedResults.Created(
                "/api/users/me",
                ToResponse(result.Value!));
        })
            .WithName("Register")
            .WithSummary("Register a user and create their first tenant")
            .WithDescription("Creates an account, tenant, Owner membership and an access token.")
            .RequireRateLimiting("identity-register")
            .Produces<AuthenticationResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        auth.MapPost("/login", async Task<Results<Ok<AuthenticationResponse>, UnauthorizedHttpResult, ProblemHttpResult, BadRequest<ProblemDetails>>> (
            LoginRequest request,
            IIdentityService identity,
            HttpContext httpContext,
            IHostEnvironment environment,
            CancellationToken cancellationToken) =>
        {
            var result = await identity.LoginAsync(
                new LoginCommand(request.Email, request.Password, request.TenantId),
                cancellationToken);

            if (result.IsFailure)
            {
                if (result.Error == IdentityErrors.TenantSuspended)
                {
                    var problem = ToProblem(result.Error);
                    return TypedResults.Problem(
                        problem.Detail,
                        statusCode: StatusCodes.Status403Forbidden,
                        title: problem.Title,
                        extensions: problem.Extensions);
                }

                return result.Error == IdentityErrors.InvalidCredentials
                    ? TypedResults.Unauthorized()
                    : TypedResults.BadRequest(ToProblem(result.Error!));
            }

            SetRefreshCookie(httpContext, result.Value!, environment);
            return TypedResults.Ok(ToResponse(result.Value!));
        })
            .WithName("Login")
            .WithSummary("Authenticate a user")
            .WithDescription("Returns a short-lived access token and sets the rotating refresh token in an HttpOnly cookie.")
            .RequireRateLimiting("identity-login")
            .Produces<AuthenticationResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        var platformAuth = endpoints.MapGroup("/api/platform/auth").WithTags("Platform Identity");
        platformAuth.MapPost("/login", async Task<Results<Ok<PlatformAuthenticationResponse>, UnauthorizedHttpResult>> (
            PlatformLoginRequest request,
            IPlatformIdentityService identity,
            CancellationToken cancellationToken) =>
        {
            var result = await identity.AuthenticateAsync(
                new PlatformLoginCommand(request.Email, request.Password, request.TwoFactorCode),
                cancellationToken);

            return result.IsSuccess
                ? TypedResults.Ok(ToPlatformResponse(result.Value!))
                : TypedResults.Unauthorized();
        })
            .WithName("PlatformLogin")
            .WithSummary("Authenticate an existing, configured platform operator")
            .WithDescription("Issues a short-lived platform-only access token; does not create accounts, assign roles, or issue refresh tokens.")
            .AllowAnonymous()
            .RequireRateLimiting("platform-login")
            .Produces<PlatformAuthenticationResponse>()
            .Produces(StatusCodes.Status401Unauthorized);

        auth.MapPost("/refresh", async Task<Results<Ok<AuthenticationResponse>, UnauthorizedHttpResult>> (
            IIdentityService identity,
            HttpContext httpContext,
            IHostEnvironment environment,
            CancellationToken cancellationToken) =>
        {
            if (!httpContext.Request.Cookies.TryGetValue(RefreshCookieName, out var refreshToken))
            {
                return TypedResults.Unauthorized();
            }

            var result = await identity.RefreshAsync(refreshToken, cancellationToken);
            if (result.IsFailure)
            {
                ClearRefreshCookie(httpContext, environment);
                return TypedResults.Unauthorized();
            }

            SetRefreshCookie(httpContext, result.Value!, environment);
            return TypedResults.Ok(ToResponse(result.Value!));
        })
            .WithName("RefreshAccessToken")
            .WithSummary("Rotate a refresh token")
            .WithDescription("Consumes the HttpOnly refresh-token cookie and returns a new access token and refresh cookie.")
            .Produces<AuthenticationResponse>()
            .Produces(StatusCodes.Status401Unauthorized);

        auth.MapPost("/logout", async Task<NoContent> (
            IIdentityService identity,
            HttpContext httpContext,
            IHostEnvironment environment,
            CancellationToken cancellationToken) =>
        {
            if (httpContext.Request.Cookies.TryGetValue(RefreshCookieName, out var refreshToken))
            {
                await identity.RevokeRefreshTokenAsync(refreshToken, cancellationToken);
            }

            ClearRefreshCookie(httpContext, environment);
            return TypedResults.NoContent();
        })
            .WithName("Logout")
            .WithSummary("Revoke the current refresh token")
            .Produces(StatusCodes.Status204NoContent);

        auth.MapPost("/forgot-password", async Task<Accepted> (
            ForgotPasswordRequest request,
            IIdentityService identity,
            CancellationToken cancellationToken) =>
        {
            await identity.RequestPasswordResetAsync(request.Email, cancellationToken);
            return TypedResults.Accepted((string?)null);
        })
            .WithName("RequestPasswordReset")
            .WithSummary("Request a password-reset email")
            .WithDescription("Always returns 202 to avoid disclosing whether an account exists.")
            .RequireRateLimiting("identity-password-reset")
            .Produces(StatusCodes.Status202Accepted)
            .Produces(StatusCodes.Status429TooManyRequests);

        auth.MapPost("/reset-password", async Task<Results<NoContent, BadRequest<ProblemDetails>>> (
            ResetPasswordRequest request,
            IIdentityService identity,
            CancellationToken cancellationToken) =>
        {
            var result = await identity.ResetPasswordAsync(
                new PasswordResetCommand(request.Email, request.Token, request.NewPassword),
                cancellationToken);
            return result.IsSuccess
                ? TypedResults.NoContent()
                : TypedResults.BadRequest(ToProblem(result.Error!));
        })
            .WithName("ResetPassword")
            .WithSummary("Reset a password using a single-use token")
            .RequireRateLimiting("identity-password-reset")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        var users = endpoints.MapGroup("/api/users")
            .WithTags("Identity")
            .RequireAuthorization();

        users.MapGet("/me", async Task<Results<Ok<UserProfileResponse>, NotFound>> (
            IIdentityService identity,
            ICurrentUser currentUser,
            CancellationToken cancellationToken) =>
        {
            var result = await identity.GetProfileAsync(currentUser.UserId, cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(ToResponse(result.Value!))
                : TypedResults.NotFound();
        })
            .WithName("GetMyProfile")
            .WithSummary("Get the current user's profile")
            .Produces<UserProfileResponse>()
            .Produces(StatusCodes.Status404NotFound);

        users.MapPut("/me", async Task<Results<Ok<UserProfileResponse>, NotFound, BadRequest<ProblemDetails>>> (
            UpdateProfileRequest request,
            IIdentityService identity,
            ICurrentUser currentUser,
            CancellationToken cancellationToken) =>
        {
            var result = await identity.UpdateProfileAsync(currentUser.UserId, request.DisplayName, cancellationToken);
            if (result.IsFailure)
            {
                return result.Error == IdentityErrors.UserNotFound
                    ? TypedResults.NotFound()
                    : TypedResults.BadRequest(ToProblem(result.Error!));
            }

            return TypedResults.Ok(ToResponse(result.Value!));
        })
            .WithName("UpdateMyProfile")
            .WithSummary("Update the current user's display name")
            .Produces<UserProfileResponse>()
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        users.MapGet("/{userId:guid}", async Task<Results<Ok<UserProfileResponse>, NotFound>> (
            Guid userId,
            IIdentityService identity,
            CancellationToken cancellationToken) =>
        {
            var result = await identity.GetTenantUserAsync(userId, cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(ToResponse(result.Value!))
                : TypedResults.NotFound();
        })
            .WithName("GetTenantUser")
            .WithSummary("Get a user profile within the current tenant")
            .RequirePermission(Permissions.UsersManage)
            .Produces<UserProfileResponse>()
            .Produces(StatusCodes.Status404NotFound);

        users.MapGet("/roles", () => TypedResults.Ok(Enum.GetNames<TenantRole>()))
            .WithName("GetTenantRoles")
            .WithSummary("List roles available for tenant membership")
            .RequirePermission(Permissions.UsersManage)
            .Produces<string[]>();

        users.MapPut("/{userId:guid}/role", async Task<Results<NoContent, NotFound, Conflict<ProblemDetails>, ForbidHttpResult, BadRequest<ProblemDetails>>> (
            Guid userId,
            ChangeRoleRequest request,
            IIdentityService identity,
            ICurrentUser currentUser,
            CancellationToken cancellationToken) =>
        {
            if (!Enum.TryParse<TenantRole>(request.Role, true, out var role) ||
                !Enum.IsDefined(role))
            {
                return TypedResults.BadRequest(ToProblem(IdentityErrors.InvalidRole));
            }

            var requesterIsOwner = currentUser.Roles.Contains("Owner", StringComparer.OrdinalIgnoreCase);
            var result = await identity.ChangeTenantRoleAsync(userId, role, requesterIsOwner, cancellationToken);
            if (result.IsFailure)
            {
                return result.Error switch
                {
                    var error when error == IdentityErrors.UserNotFound => TypedResults.NotFound(),
                    var error when error == IdentityErrors.RoleChangeForbidden => TypedResults.Forbid(),
                    var error when error == IdentityErrors.LastOwner => TypedResults.Conflict(ToProblem(error)),
                    _ => TypedResults.BadRequest(ToProblem(result.Error!))
                };
            }

            return TypedResults.NoContent();
        })
            .WithName("ChangeTenantUserRole")
            .WithSummary("Change a user's role in the current tenant")
            .RequirePermission(Permissions.UsersManage)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        return endpoints;
    }

    private static RateLimitPartition<string> CreateRateLimit(
        HttpContext context,
        int permits,
        TimeSpan window) =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permits,
                Window = window,
                QueueLimit = 0,
                AutoReplenishment = true
            });

    private static void SetRefreshCookie(
        HttpContext httpContext,
        AuthenticationSession session,
        IHostEnvironment environment)
    {
        httpContext.Response.Cookies.Append(
            RefreshCookieName,
            session.RefreshToken,
            new CookieOptions
            {
                HttpOnly = true,
                Secure = !environment.IsDevelopment(),
                SameSite = SameSiteMode.Strict,
                Path = "/api/auth",
                Expires = session.RefreshTokenExpiresAt
            });
    }

    private static void ClearRefreshCookie(HttpContext httpContext, IHostEnvironment environment) =>
        httpContext.Response.Cookies.Delete(
            RefreshCookieName,
            new CookieOptions
            {
                HttpOnly = true,
                Secure = !environment.IsDevelopment(),
                SameSite = SameSiteMode.Strict,
                Path = "/api/auth"
            });

    private static AuthenticationResponse ToResponse(AuthenticationSession session) =>
        new(session.AccessToken, session.AccessTokenExpiresAt, ToResponse(session.User));

    private static PlatformAuthenticationResponse ToPlatformResponse(PlatformAuthenticationSession session) =>
        new(session.AccessToken, session.AccessTokenExpiresAt, session.UserId, session.Roles);

    private static UserProfileResponse ToResponse(UserProfile user) =>
        new(user.Id, user.DisplayName, user.Email, user.TenantId, user.Role);

    private static ProblemDetails ToProblem(Error error) =>
        new()
        {
            Status = error == IdentityErrors.EmailAlreadyRegistered
                ? StatusCodes.Status409Conflict
                : StatusCodes.Status400BadRequest,
            Title = error.Code,
            Detail = error.Description
        };
}

/// <summary>Payload used to register an account and its first tenant.</summary>
public sealed record RegisterRequest
{
    /// <summary>Name of the new tenant.</summary>
    [Required, StringLength(200, MinimumLength = 1)]
    public required string TenantName { get; init; }

    /// <summary>Display name of the account owner.</summary>
    [Required, StringLength(200, MinimumLength = 1)]
    public required string DisplayName { get; init; }

    /// <summary>Email address used to sign in.</summary>
    [Required, EmailAddress, StringLength(256)]
    public required string Email { get; init; }

    /// <summary>Password for the new account.</summary>
    [Required, StringLength(128, MinimumLength = 12)]
    public required string Password { get; init; }
}

/// <summary>Credentials and optional tenant selection for sign-in.</summary>
public sealed record LoginRequest
{
    /// <summary>Account email address.</summary>
    [Required, EmailAddress, StringLength(256)]
    public required string Email { get; init; }

    /// <summary>Account password.</summary>
    [Required, StringLength(128, MinimumLength = 1)]
    public required string Password { get; init; }

    /// <summary>Tenant to activate when the user belongs to multiple tenants.</summary>
    public Guid? TenantId { get; init; }
}

/// <summary>Credentials for an already provisioned platform operator.</summary>
public sealed record PlatformLoginRequest
{
    [Required, EmailAddress, StringLength(256)]
    public required string Email { get; init; }

    [Required, StringLength(128, MinimumLength = 1)]
    public required string Password { get; init; }

    [StringLength(10)]
    public string? TwoFactorCode { get; init; }
}

/// <summary>Payload for requesting a password reset email.</summary>
public sealed record ForgotPasswordRequest
{
    /// <summary>Email address for the account.</summary>
    [Required, EmailAddress, StringLength(256)]
    public required string Email { get; init; }
}

/// <summary>Payload for setting a new password.</summary>
public sealed record ResetPasswordRequest
{
    /// <summary>Email address for the account.</summary>
    [Required, EmailAddress, StringLength(256)]
    public required string Email { get; init; }

    /// <summary>Single-use token received by email.</summary>
    [Required]
    public required string Token { get; init; }

    /// <summary>New account password.</summary>
    [Required, StringLength(128, MinimumLength = 12)]
    public required string NewPassword { get; init; }
}

/// <summary>Payload for changing the current user's display name.</summary>
public sealed record UpdateProfileRequest
{
    /// <summary>New display name.</summary>
    [Required, StringLength(200, MinimumLength = 1)]
    public required string DisplayName { get; init; }
}

/// <summary>Payload for changing a tenant membership role.</summary>
public sealed record ChangeRoleRequest
{
    /// <summary>One of Owner, Admin, Editor or Viewer.</summary>
    [Required, StringLength(20)]
    public required string Role { get; init; }
}

/// <summary>Authenticated access token and current user profile.</summary>
public sealed record AuthenticationResponse(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    UserProfileResponse User);

/// <summary>Short-lived access token for a configured platform operator; no tenant membership is included.</summary>
public sealed record PlatformAuthenticationResponse(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    Guid UserId,
    IReadOnlyCollection<string> Roles);

/// <summary>Public profile of a user within the active tenant.</summary>
public sealed record UserProfileResponse(
    Guid Id,
    string DisplayName,
    string Email,
    Guid TenantId,
    TenantRole Role);
