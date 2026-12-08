namespace Buildy.Modules.Sites.Application.Options;

public sealed class SitesOptions
{
    public const string SectionName = "Sites";

    /// <summary>Free subdomains are served as {slug}.{BaseDomain}.</summary>
    public string BaseDomain { get; set; } = "buildy.local";

    public string BlobContainerName { get; set; } = "blobs";

    public long MaxMediaFileSizeBytes { get; set; } = 5 * 1024 * 1024;

    public string[] AllowedMediaMimeTypes { get; set; } =
    [
        "image/jpeg",
        "image/png",
        "image/webp",
        "image/gif"
    ];

    /// <summary>A custom domain is verified with a TXT record "{prefix}.{domain}" holding the token.</summary>
    public string DomainVerificationPrefix { get; set; } = "_buildy-verify";

    /// <summary>
    /// Where customers point their domain (CNAME), e.g. the Front Door endpoint. Empty means
    /// "sites.{BaseDomain}".
    /// </summary>
    public string? CustomDomainTarget { get; set; }

    /// <summary>How long public pages may be cached by the server cache and by browsers/CDN.</summary>
    public int PublicCacheSeconds { get; set; } = 300;

    /// <summary>
    /// Requests per minute and client IP allowed on the public site route (Tarea 15B); 0 disables the
    /// limit. Behind an edge, the client IP must come from X-Forwarded-For (ForwardedHeaders),
    /// otherwise every visitor shares the edge IP.
    /// </summary>
    public int PublicRequestsPerMinute { get; set; } = 120;

    public string ResolveCustomDomainTarget() =>
        string.IsNullOrWhiteSpace(CustomDomainTarget)
            ? $"sites.{BaseDomain.Trim().Trim('.')}"
            : CustomDomainTarget.Trim().TrimEnd('.');
}
