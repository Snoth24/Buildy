using Buildy.BuildingBlocks.Application.Events;
using Buildy.Modules.Sites.Domain.Events;
using Microsoft.Extensions.Logging;

namespace Buildy.Modules.Sites.Infrastructure.Events;

public sealed class SiteLifecycleDomainEventHandler(ILogger<SiteLifecycleDomainEventHandler> logger) :
    IDomainEventHandler<SiteCreatedDomainEvent>,
    IDomainEventHandler<SitePublishedDomainEvent>,
    IDomainEventHandler<SiteUnpublishedDomainEvent>,
    IDomainEventHandler<SiteDuplicatedDomainEvent>
{
    public Task Handle(SiteCreatedDomainEvent domainEvent, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        logger.LogInformation(
            "Domain event {DomainEventId} created website {WebsiteId} for tenant {TenantId}.",
            domainEvent.EventId,
            domainEvent.WebsiteId,
            domainEvent.TenantId);
        return Task.CompletedTask;
    }

    public Task Handle(SitePublishedDomainEvent domainEvent, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        logger.LogInformation(
            "Domain event {DomainEventId} published website {WebsiteId} for tenant {TenantId}.",
            domainEvent.EventId,
            domainEvent.WebsiteId,
            domainEvent.TenantId);
        return Task.CompletedTask;
    }

    public Task Handle(SiteUnpublishedDomainEvent domainEvent, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        logger.LogInformation(
            "Domain event {DomainEventId} unpublished website {WebsiteId} for tenant {TenantId}.",
            domainEvent.EventId,
            domainEvent.WebsiteId,
            domainEvent.TenantId);
        return Task.CompletedTask;
    }

    public Task Handle(SiteDuplicatedDomainEvent domainEvent, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        logger.LogInformation(
            "Domain event {DomainEventId} duplicated website {WebsiteId} for tenant {TenantId}.",
            domainEvent.EventId,
            domainEvent.WebsiteId,
            domainEvent.TenantId);
        return Task.CompletedTask;
    }
}
