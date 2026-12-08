using Buildy.BuildingBlocks.SharedKernel.Domain;
using Xunit;

namespace Buildy.BuildingBlocks.Tests;

public sealed class AggregateRootTests
{
    [Fact]
    public void Domain_events_can_be_collected_and_cleared()
    {
        var aggregate = new TestAggregate(Guid.NewGuid());
        var domainEvent = new TestDomainEvent();

        aggregate.AddDomainEvent(domainEvent);

        Assert.Contains(domainEvent, aggregate.DomainEvents);

        aggregate.ClearDomainEvents();

        Assert.Empty(aggregate.DomainEvents);
    }

    private sealed class TestAggregate(Guid id) : AggregateRoot<Guid>(id)
    {
    }

    private sealed record TestDomainEvent : IDomainEvent
    {
        public Guid EventId { get; init; } = Guid.NewGuid();
    }
}
