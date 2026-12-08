using Buildy.BuildingBlocks.Application.Events;
using Buildy.Modules.Sites.Application.Events;
using Buildy.Modules.Sites.Domain.Events;

namespace Buildy.Modules.Sites.Infrastructure.Events;

public sealed class LeadCapturedDomainEventHandler(IOutbox outbox)
    : IDomainEventHandler<LeadCapturedDomainEvent>
{
    public Task Handle(LeadCapturedDomainEvent domainEvent, CancellationToken cancellationToken) =>
        outbox.EnqueueAsync(
            new LeadCapturedNotificationRequested(
                domainEvent.EventId,
                domainEvent.LeadId,
                domainEvent.WebsiteId,
                domainEvent.TenantId,
                domainEvent.Source),
            cancellationToken);
}
