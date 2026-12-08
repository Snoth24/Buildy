using Buildy.BuildingBlocks.SharedKernel.Domain;

namespace Buildy.BuildingBlocks.Application.Events;

public interface IDomainEventHandler<in TDomainEvent>
    where TDomainEvent : IDomainEvent
{
    Task Handle(TDomainEvent domainEvent, CancellationToken cancellationToken);
}
