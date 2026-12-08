namespace Buildy.BuildingBlocks.Application.Events;

public interface IIntegrationEventDispatcher
{
    Task DispatchAsync(string eventType, string payload, CancellationToken cancellationToken);
}
