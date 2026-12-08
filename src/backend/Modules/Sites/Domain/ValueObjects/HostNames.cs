using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace Buildy.Modules.Sites.Domain.ValueObjects;

/// <summary>Host name rules for published sites: free subdomains and custom domains.</summary>
public static partial class HostNames
{
    private static readonly IdnMapping Idn = new();

    /// <summary>Lowercase host without port or trailing dot; null when it is not a host name.</summary>
    public static string? NormalizeHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return null;
        }

        var value = host.Trim().ToLowerInvariant();
        if (value.StartsWith('['))
        {
            return null; // IPv6 literal
        }

        var colon = value.LastIndexOf(':');
        if (colon >= 0)
        {
            value = value[..colon];
        }

        value = value.TrimEnd('.');
        return value.Length is > 0 and <= 253 ? value : null;
    }

    /// <summary>
    /// Validates a custom domain entered by a user (e.g. "WWW.MiNegocio.pe", "https://minegocio.com/").
    /// Rejects IPs, single labels, the platform domain and its subdomains.
    /// </summary>
    public static bool TryNormalizeCustomDomain(string? input, string baseDomain, out string domain)
    {
        domain = string.Empty;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var value = input.Trim();
        var scheme = value.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0)
        {
            value = value[(scheme + 3)..];
        }

        var slash = value.IndexOfAny(['/', '?', '#']);
        if (slash >= 0)
        {
            value = value[..slash];
        }

        if (value.Contains('@') || NormalizeHost(value) is not { } host)
        {
            return false;
        }

        try
        {
            host = Idn.GetAscii(host);
        }
        catch (ArgumentException)
        {
            return false;
        }

        if (IPAddress.TryParse(host, out _) || !DomainRegex().IsMatch(host))
        {
            return false;
        }

        var platform = baseDomain.Trim().Trim('.').ToLowerInvariant();
        if (platform.Length > 0 && (host == platform || host.EndsWith("." + platform, StringComparison.Ordinal)))
        {
            return false;
        }

        domain = host;
        return true;
    }

    /// <summary>"{slug}.{baseDomain}" → slug; null for any other host.</summary>
    public static string? SubdomainSlug(string host, string baseDomain)
    {
        var suffix = "." + baseDomain.Trim().Trim('.').ToLowerInvariant();
        if (!host.EndsWith(suffix, StringComparison.Ordinal))
        {
            return null;
        }

        var label = host[..^suffix.Length];
        return label.Length > 0 && !label.Contains('.') ? label : null;
    }

    // Labels of 1-63 chars (letters, digits, inner hyphens), at least two labels, alphabetic or punycode TLD.
    [GeneratedRegex(@"^(?=.{4,253}$)(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+(?:[a-z]{2,63}|xn--[a-z0-9-]{1,59})$")]
    private static partial Regex DomainRegex();
}
