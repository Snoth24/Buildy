namespace Buildy.BuildingBlocks.SharedKernel.Domain;

public interface IDomainEvent
{
    Guid EventId { get; }
}
