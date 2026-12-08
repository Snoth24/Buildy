using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Application.CQRS;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Sites.Application.Abstractions;
using Buildy.Modules.Sites.Application.Caching;
using Buildy.Modules.Sites.Application.Contracts;
using Buildy.Modules.Sites.Application.Mappings;
using Buildy.Modules.Sites.Application.Options;
using Buildy.Modules.Sites.Application.Publishing;
using Buildy.Modules.Sites.Domain.Errors;

namespace Buildy.Modules.Sites.Application.UseCases.Websites;

public sealed record PublishWebsiteCommand(Guid WebsiteId) : ICommand<Result<WebsiteDto>>;

public sealed record UnpublishWebsiteCommand(Guid WebsiteId) : ICommand<Result<WebsiteDto>>;

/// <summary>
/// Publishes (or republishes) a website: freezes its current content into a snapshot that the
/// public site serves, so later builder edits stay private until the next publish.
/// </summary>
public sealed class PublishWebsiteHandler(
    ICurrentTenant currentTenant,
    ISitesRepository repository,
    SitesOptions options,
    IAuditLogger auditLogger,
    ICacheService? cache = null) : ICommandHandler<PublishWebsiteCommand, Result<WebsiteDto>>
{
    public async Task<Result<WebsiteDto>> Handle(PublishWebsiteCommand command, CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is null || currentTenant.TenantId == Guid.Empty)
        {
            return Result<WebsiteDto>.Failure(SiteErrors.TenantRequired);
        }

        var website = await repository.GetWebsiteWithPagesAsync(command.WebsiteId, cancellationToken);
        if (website is null)
        {
            return Result<WebsiteDto>.Failure(SiteErrors.WebsiteNotFound);
        }

        var now = DateTimeOffset.UtcNow;
        var snapshot = PublishedSiteSnapshot.From(website, now).ToJson();
        var publishResult = website.Publish(options.BaseDomain, snapshot, now);
        if (publishResult.IsFailure)
        {
            return Result<WebsiteDto>.Failure(publishResult.Error!);
        }

        await repository.SaveChangesAsync(cancellationToken);
        await SitesCache.InvalidateWebsiteAsync(cache, website, cancellationToken);
        await PublishedSiteCache.InvalidateWebsiteAsync(cache, website.Id, hosts: true, cancellationToken);

        await auditLogger.LogAsync(
            new AuditEntry(
                AuditActions.SitePublished,
                "Website",
                website.Id.ToString(),
                new Dictionary<string, string> { ["slug"] = website.Slug }),
            cancellationToken);

        return Result<WebsiteDto>.Success(SiteDtoMapper.ToDto(website));
    }
}

public sealed class UnpublishWebsiteHandler(
    ICurrentTenant currentTenant,
    ISitesRepository repository,
    IAuditLogger auditLogger,
    ICacheService? cache = null) : ICommandHandler<UnpublishWebsiteCommand, Result<WebsiteDto>>
{
    public async Task<Result<WebsiteDto>> Handle(UnpublishWebsiteCommand command, CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is null || currentTenant.TenantId == Guid.Empty)
        {
            return Result<WebsiteDto>.Failure(SiteErrors.TenantRequired);
        }

        var website = await repository.GetWebsiteWithPagesAsync(command.WebsiteId, cancellationToken);
        if (website is null)
        {
            return Result<WebsiteDto>.Failure(SiteErrors.WebsiteNotFound);
        }

        website.Unpublish();
        await repository.SaveChangesAsync(cancellationToken);
        await SitesCache.InvalidateWebsiteAsync(cache, website, cancellationToken);
        await PublishedSiteCache.InvalidateWebsiteAsync(cache, website.Id, hosts: false, cancellationToken);

        await auditLogger.LogAsync(
            new AuditEntry(AuditActions.SiteUnpublished, "Website", website.Id.ToString(), null),
            cancellationToken);

        return Result<WebsiteDto>.Success(SiteDtoMapper.ToDto(website));
    }
}
