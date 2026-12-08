namespace Buildy.BuildingBlocks.Application.Events;

public interface IOutbox
{
    Task EnqueueAsync<T>(T message, CancellationToken ct)
        where T : IIntegrationEvent;
}
