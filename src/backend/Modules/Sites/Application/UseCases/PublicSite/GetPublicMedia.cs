using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Application.CQRS;
using Buildy.Modules.Sites.Application.Abstractions;
using Buildy.Modules.Sites.Application.Options;
using Buildy.Modules.Sites.Domain.ValueObjects;

namespace Buildy.Modules.Sites.Application.UseCases.PublicSite;

/// <summary>An anonymous request for <c>/api/sites/public/media/{id}</c>, with the Host it arrived on.</summary>
public sealed record GetPublicMediaQuery(string? Host, Guid MediaFileId) : IQuery<PublicMediaResult?>;

/// <summary>What the route needs to stream the file.</summary>
public sealed record PublicMediaResult(string BlobPath, string MimeType);

/// <summary>
/// Serves an image attached to a website (library files are never public). Fix B2-1: published pages
/// reference media by a site-relative path, so on a site's host the file must belong to that site's
/// tenant; otherwise one tenant could show another tenant's images as its own. On any other host
/// (the API or portal origin used by the editor preview) the file is served as before.
/// </summary>
public sealed class GetPublicMediaHandler(
    ISitesRepository repository,
    SitesOptions options,
    ICacheService? cache = null,
    ITenantStatusReader? tenantStatus = null) : IQueryHandler<GetPublicMediaQuery, PublicMediaResult?>
{
    private readonly PublicSiteLookup _lookup = new(repository, options, cache);

    public async Task<PublicMediaResult?> Handle(GetPublicMediaQuery query, CancellationToken cancellationToken)
    {
        var media = await repository.GetPublicMediaFileAsync(query.MediaFileId, cancellationToken);
        if (media is null)
        {
            return null;
        }

        // SA-03: nothing of a suspended tenant is served, on any host.
        if (tenantStatus is not null && await tenantStatus.IsSuspendedAsync(media.TenantId, cancellationToken))
        {
            return null;
        }

        var host = HostNames.NormalizeHost(query.Host);
        if (host is not null && PublicSiteLookup.IsDnsHost(host) &&
            await _lookup.ResolveHostAsync(host, cancellationToken) is Guid websiteId)
        {
            var site = await _lookup.LoadSnapshotAsync(websiteId, cancellationToken);
            if (site.TenantId != media.TenantId)
            {
                return null;
            }
        }

        return new PublicMediaResult(media.BlobPath, media.MimeType);
    }
}
