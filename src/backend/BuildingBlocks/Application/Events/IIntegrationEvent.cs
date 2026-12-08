namespace Buildy.BuildingBlocks.Application.Events;

public interface IIntegrationEvent
{
    Guid EventId { get; }
}
