using Buildy.BuildingBlocks.Application.Events;
using Buildy.BuildingBlocks.SharedKernel.Domain;

namespace Buildy.BuildingBlocks.Infrastructure.Events;

public sealed class DomainEventHandlerInvoker<TDomainEvent>(
    IEnumerable<IDomainEventHandler<TDomainEvent>> handlers) : IDomainEventHandlerInvoker
    where TDomainEvent : IDomainEvent
{
    public Type EventType => typeof(TDomainEvent);

    public async Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken)
    {
        if (domainEvent is not TDomainEvent typedEvent)
        {
            throw new ArgumentException($"Expected a {typeof(TDomainEvent).Name} event.", nameof(domainEvent));
        }

        foreach (var handler in handlers)
        {
            await handler.Handle(typedEvent, cancellationToken).ConfigureAwait(false);
        }
    }
}
