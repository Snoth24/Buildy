using Buildy.BuildingBlocks.Application.CQRS;
using Buildy.Modules.Sites.Application.Options;
using Buildy.Modules.Sites.Application.Publishing;
using Buildy.Modules.Sites.Application.UseCases.PublicSite;

namespace Buildy.Api.Endpoints.Sites;

/// <summary>
/// Serves published sites as static HTML by Host header (Tarea 11): "{slug}.{BaseDomain}" or a
/// verified custom domain. It is a catch-all GET/HEAD route, so every explicit route (/api, /health,
/// /openapi) wins over it; unknown /api paths still get a plain 404.
/// </summary>
public static class PublicSiteEndpoints
{
    public static IEndpointRouteBuilder MapPublicSiteEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapMethods("/{**path}", [HttpMethods.Get, HttpMethods.Head], async (
                HttpContext context,
                IQueryHandler<GetPublicPageQuery, PublicPageResult> handler,
                SitesOptions options,
                CancellationToken cancellationToken) =>
            {
                var path = context.Request.Path.Value ?? "/";
                if (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) ||
                    path.Equals("/api", StringComparison.OrdinalIgnoreCase))
                {
                    return Results.NotFound();
                }

                var page = await handler.Handle(
                    new GetPublicPageQuery(context.Request.Host.Value, path),
                    cancellationToken);

                var headers = context.Response.Headers;
                headers.ContentSecurityPolicy = PublishedSiteRenderer.ContentSecurityPolicy;
                headers.XContentTypeOptions = "nosniff";
                headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
                headers.CacheControl = page.StatusCode == StatusCodes.Status200OK
                    ? $"public, max-age={Math.Clamp(options.PublicCacheSeconds, 0, 3600)}"
                    : "no-store";

                return Results.Content(page.Html, page.ContentType, statusCode: page.StatusCode);
            })
            .AllowAnonymous()
            .RequireRateLimiting(PublicSiteRateLimitPolicy.PolicyName)
            .ExcludeFromDescription()
            .WithName("PublicSite");

        return endpoints;
    }
}
