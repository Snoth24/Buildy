using Buildy.BuildingBlocks.Application.Events;
using Microsoft.Extensions.DependencyInjection;

namespace Buildy.BuildingBlocks.Infrastructure.Events;

public sealed class IntegrationEventDispatcher(IServiceProvider serviceProvider) : IIntegrationEventDispatcher
{
    public async Task DispatchAsync(
        string eventType,
        string payload,
        CancellationToken cancellationToken)
    {
        var invoker = serviceProvider.GetServices<IIntegrationEventHandlerInvoker>()
            .SingleOrDefault(candidate => candidate.EventType == eventType);

        if (invoker is null)
        {
            throw new InvalidOperationException($"No handler is registered for integration event '{eventType}'.");
        }

        await invoker.HandleAsync(payload, cancellationToken).ConfigureAwait(false);
    }
}
