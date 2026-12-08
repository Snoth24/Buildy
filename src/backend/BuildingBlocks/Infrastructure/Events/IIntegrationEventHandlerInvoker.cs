namespace Buildy.BuildingBlocks.Infrastructure.Events;

public interface IIntegrationEventHandlerInvoker
{
    string EventType { get; }

    Task HandleAsync(string payload, CancellationToken cancellationToken);
}
