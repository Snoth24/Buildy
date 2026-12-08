using Buildy.BuildingBlocks.SharedKernel.Domain;

namespace Buildy.BuildingBlocks.Application.Events;

public interface IDomainEventDispatcher
{
    Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken);
}
