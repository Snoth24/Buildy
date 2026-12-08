using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Application.CQRS;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Sites.Application.Abstractions;
using Buildy.Modules.Sites.Application.Caching;
using Buildy.Modules.Sites.Application.Content;
using Buildy.Modules.Sites.Application.Publishing;
using Buildy.Modules.Sites.Domain.Errors;

namespace Buildy.Modules.Sites.Application.UseCases.Websites;

public sealed record DeleteWebsiteCommand(Guid WebsiteId) : ICommand<Result>;

public sealed class DeleteWebsiteHandler(
    ICurrentTenant currentTenant,
    ISitesRepository repository,
    IPlanLimitService planLimitService,
    IAuditLogger auditLogger,
    ICacheService? cache = null) : ICommandHandler<DeleteWebsiteCommand, Result>
{
    public async Task<Result> Handle(DeleteWebsiteCommand command, CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is null || currentTenant.TenantId == Guid.Empty)
        {
            return Result.Failure(SiteErrors.TenantRequired);
        }

        var website = await repository.GetWebsiteWithPagesAsync(command.WebsiteId, cancellationToken);
        if (website is null)
        {
            return Result.Failure(SiteErrors.WebsiteNotFound);
        }

        var pages = website.Pages.Count;
        var objects = CanvasContent.CountObjects(website);
        var hadCustomDomain = website.CustomDomain is not null;
        repository.RemoveWebsite(website);
        await repository.SaveChangesAsync(cancellationToken);
        await SitesCache.InvalidateWebsiteAsync(cache, website, cancellationToken);
        await SitePlanLimits.ReleaseWebsiteAsync(planLimitService, website.Id, pages, objects, cancellationToken);
        if (hadCustomDomain)
        {
            await SitePlanLimits.ReleaseCustomDomainAsync(planLimitService, cancellationToken);
        }

        await PublishedSiteCache.InvalidateWebsiteAsync(cache, website.Id, hosts: true, cancellationToken);

        await auditLogger.LogAsync(
            new AuditEntry(AuditActions.SiteDeleted, "Website", command.WebsiteId.ToString(), null),
            cancellationToken);

        return Result.Success();
    }
}
