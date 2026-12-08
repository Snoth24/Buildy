using Buildy.BuildingBlocks.Application.Events;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Buildy.BuildingBlocks.Infrastructure.Events;

public sealed class DomainEventDispatcher(IServiceProvider serviceProvider) : IDomainEventDispatcher
{
    public async Task DispatchAsync(
        IReadOnlyCollection<IDomainEvent> domainEvents,
        CancellationToken cancellationToken)
    {
        foreach (var domainEvent in domainEvents)
        {
            var invokers = serviceProvider.GetServices<IDomainEventHandlerInvoker>()
                .Where(invoker => invoker.EventType == domainEvent.GetType());

            foreach (var invoker in invokers)
            {
                await invoker.HandleAsync(domainEvent, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
