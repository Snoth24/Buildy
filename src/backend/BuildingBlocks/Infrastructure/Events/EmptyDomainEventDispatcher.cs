using Buildy.BuildingBlocks.Application.Events;
using Buildy.BuildingBlocks.SharedKernel.Domain;

namespace Buildy.BuildingBlocks.Infrastructure.Events;

public sealed class EmptyDomainEventDispatcher : IDomainEventDispatcher
{
    public static EmptyDomainEventDispatcher Instance { get; } = new();

    private EmptyDomainEventDispatcher()
    {
    }

    public Task DispatchAsync(
        IReadOnlyCollection<IDomainEvent> domainEvents,
        CancellationToken cancellationToken) =>
        Task.CompletedTask;
}
