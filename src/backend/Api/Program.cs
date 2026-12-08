using System.Security.Claims;
using System.Text;
using Buildy.Api.Middleware;
using Buildy.BuildingBlocks.Caching;
using Buildy.Modules.AI.Infrastructure;
using Buildy.Modules.Billing.Infrastructure;
using Buildy.Api.Endpoints.Ai;
using Buildy.Api.Endpoints.Billing;
using Buildy.Api.Endpoints.Identity;
using Buildy.Api.Endpoints.PlatformAdmin;
using Buildy.Api.Endpoints.Sites;
using Buildy.Modules.Identity.Infrastructure;
using Buildy.Modules.Identity.Infrastructure.Authentication;
using Buildy.Modules.Sites.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.HttpLogging;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

// Module configuration (alcance §3.8): config/modules/*.json are defaults with the lowest
// precedence, so appsettings.*, user-secrets and environment variables can override them.
var moduleConfigDirectory = Path.Combine(builder.Environment.ContentRootPath, "config", "modules");
if (Directory.Exists(moduleConfigDirectory))
{
    var position = 0;
    foreach (var file in Directory.EnumerateFiles(moduleConfigDirectory, "*.json").Order(StringComparer.Ordinal))
    {
        var source = new JsonConfigurationSource { Path = file, Optional = false, ReloadOnChange = false };
        source.ResolveFileProvider();
        builder.Configuration.Sources.Insert(position++, source);
    }
}

builder.AddServiceDefaults();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddValidation();
builder.Services.AddHttpLogging(options =>
{
    options.LoggingFields =
        HttpLoggingFields.RequestMethod |
        HttpLoggingFields.RequestPath |
        HttpLoggingFields.ResponseStatusCode |
        HttpLoggingFields.Duration;
});
builder.Services.AddBuildyCaching(builder.Configuration);
builder.Services.AddBuildyForwardedHeaders(builder.Configuration);
builder.Services.AddIdentityEndpointServices();
builder.Services.AddIdentityInfrastructure(builder.Configuration);
builder.Services.AddBillingInfrastructure(builder.Configuration);
builder.Services.AddSitesInfrastructure(builder.Configuration);
builder.Services.AddAiInfrastructure(builder.Configuration);
builder.Services.AddHealthChecks()
    .AddCheck<SqlServerHealthCheck>("sqlserver", tags: ["ready"]);
var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
if (string.IsNullOrWhiteSpace(jwtOptions.Issuer) ||
    string.IsNullOrWhiteSpace(jwtOptions.Audience) ||
    jwtOptions.SigningKey.Length < 32)
{
    throw new InvalidOperationException(
        "Configure Authentication:Jwt:Issuer, Audience and a 32-character SigningKey using user-secrets or environment variables.");
}

var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SigningKey));
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKey,
            ValidateLifetime = true,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = "sub",
            RoleClaimType = ClaimTypes.Role
        };
    });

var app = builder.Build();

// First: rate limiting, authentication, HTTPS redirection and logging must see the real client
// IP and scheme. X-Forwarded-* is only read from trusted proxies (ForwardedHeaders:KnownNetworks).
app.UseForwardedHeaders();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseExceptionHandler();
app.UseHttpLogging();
app.UseStatusCodePages();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapDefaultEndpoints();
app.MapIdentityEndpoints();
app.MapPlatformAuditEndpoints();
app.MapBillingEndpoints();
app.MapPlatformBillingEndpoints();
app.MapPlatformUsageEndpoints();
app.MapSitesEndpoints();
app.MapAiEndpoints();
app.MapPlatformTenantEndpoints();
app.MapPlatformUserEndpoints();
app.MapPlatformMembershipEndpoints();

app.Run();
