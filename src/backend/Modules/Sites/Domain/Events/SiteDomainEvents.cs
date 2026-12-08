using Buildy.BuildingBlocks.SharedKernel.Domain;

namespace Buildy.Modules.Sites.Domain.Events;

public sealed record SiteCreatedDomainEvent(Guid WebsiteId, Guid TenantId, string Slug) : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
}

public sealed record SitePublishedDomainEvent(Guid WebsiteId, Guid TenantId, string PublishedUrl) : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
}

public sealed record SiteUnpublishedDomainEvent(Guid WebsiteId, Guid TenantId) : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
}

public sealed record SiteDuplicatedDomainEvent(Guid WebsiteId, Guid SourceWebsiteId, Guid TenantId) : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
}

public sealed record LeadCapturedDomainEvent(Guid LeadId, Guid WebsiteId, Guid TenantId, string Source) : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
}
