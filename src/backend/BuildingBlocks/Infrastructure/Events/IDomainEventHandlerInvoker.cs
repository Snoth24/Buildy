using Buildy.BuildingBlocks.SharedKernel.Domain;

namespace Buildy.BuildingBlocks.Infrastructure.Events;

public interface IDomainEventHandlerInvoker
{
    Type EventType { get; }

    Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken);
}
