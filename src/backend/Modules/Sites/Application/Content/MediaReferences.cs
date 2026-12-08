using System.Text.RegularExpressions;
using Buildy.Modules.Sites.Application.Abstractions;

namespace Buildy.Modules.Sites.Application.Content;

/// <summary>
/// Fix B2-1: user content (section props and styles, page and website SEO, settings) may only refer
/// to Buildy media files of the current tenant. Media URLs are recognised by their path, on any host
/// or relative: <c>/api/sites/public/media/{id}</c> (website images) and
/// <c>/api/sites/media/{id}/content</c> (library). Each id is looked up through the tenant-filtered
/// repository, so a file of another tenant, or one that does not exist, is rejected.
/// </summary>
public static partial class MediaReferences
{
    /// <summary>Media file ids referenced anywhere in the given texts (JSON or plain URLs).</summary>
    public static IReadOnlySet<Guid> FindIds(IEnumerable<string?> contents)
    {
        var ids = new HashSet<Guid>();
        foreach (var content in contents)
        {
            if (string.IsNullOrEmpty(content))
            {
                continue;
            }

            // Percent-encoded paths (/api/sites/public/med%69a/...) are decoded the way the server routes them.
            foreach (Match match in MediaPath().Matches(content).Concat(MediaPath().Matches(Unescape(content))))
            {
                if (Guid.TryParse(match.Groups["id"].Value, out var id))
                {
                    ids.Add(id);
                }
            }
        }

        return ids;
    }

    /// <summary>True when every referenced media file belongs to the current tenant.</summary>
    public static async Task<bool> AreOwnedAsync(
        ISitesRepository repository,
        IEnumerable<string?> contents,
        CancellationToken ct)
    {
        foreach (var id in FindIds(contents))
        {
            if (await repository.GetMediaFileAsync(id, ct) is null)
            {
                return false;
            }
        }

        return true;
    }

    private static string Unescape(string content)
    {
        try
        {
            return Uri.UnescapeDataString(content);
        }
        catch (UriFormatException)
        {
            return content;
        }
    }

    // JSON may escape the slashes ("\/"); ids may be written with or without hyphens.
    [GeneratedRegex(
        @"(?:/|\\/)api(?:/|\\/)sites(?:/|\\/)(?:public(?:/|\\/))?media(?:/|\\/)(?<id>[0-9a-fA-F]{8}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{12})",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex MediaPath();
}
