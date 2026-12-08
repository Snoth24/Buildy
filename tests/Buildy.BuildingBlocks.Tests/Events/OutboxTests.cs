using Buildy.BuildingBlocks.Application.Events;
using Buildy.BuildingBlocks.Application.Notifications;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Infrastructure;
using Buildy.BuildingBlocks.Infrastructure.Events;
using Buildy.BuildingBlocks.Infrastructure.Persistence;
using Buildy.BuildingBlocks.Infrastructure.Persistence.Outbox;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Buildy.BuildingBlocks.Tests.Events;

public sealed class OutboxTests
{
    [Fact]
    public async Task Persists_domain_changes_and_outbox_message_in_one_transaction()
    {
        var clock = new MutableTimeProvider(DateTimeOffset.UtcNow);
        await using var connection = await CreateConnectionAsync();
        await using var provider = CreateProvider(connection, clock, failDomainEvent: false);
        await using var scope = provider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TestDbContext>();
        await dbContext.Database.EnsureCreatedAsync();

        var aggregate = new TestAggregate(Guid.NewGuid());
        dbContext.Aggregates.Add(aggregate);

        var savedCount = await dbContext.SaveChangesAsync();

        Assert.Equal(2, savedCount);
        Assert.Empty(aggregate.DomainEvents);
        Assert.Single(await dbContext.Aggregates.ToListAsync());
        Assert.Contains(
            await dbContext.OutboxMessages.AsNoTracking().ToListAsync(),
            message => message.Id == aggregate.EventId &&
                       message.Status == OutboxMessageStatus.Pending);
    }

    [Fact]
    public async Task Rolls_back_domain_changes_when_event_dispatch_fails()
    {
        var clock = new MutableTimeProvider(DateTimeOffset.UtcNow);
        await using var connection = await CreateConnectionAsync();
        await using var provider = CreateProvider(connection, clock, failDomainEvent: true);
        var aggregateId = Guid.NewGuid();

        await using (var scope = provider.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<TestDbContext>();
            await dbContext.Database.EnsureCreatedAsync();
            dbContext.Aggregates.Add(new TestAggregate(aggregateId));

            await Assert.ThrowsAsync<InvalidOperationException>(() => dbContext.SaveChangesAsync());
        }

        await using var verificationScope = provider.CreateAsyncScope();
        var verificationContext = verificationScope.ServiceProvider.GetRequiredService<TestDbContext>();
        Assert.Empty(await verificationContext.Aggregates.AsNoTracking().ToListAsync());
        Assert.Empty(await verificationContext.OutboxMessages.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task Retries_outbox_delivery_with_same_idempotency_key_without_repeating_effects()
    {
        var clock = new MutableTimeProvider(DateTimeOffset.UtcNow);
        var delivery = new IdempotentDelivery(failAfterFirstEffect: true);
        await using var connection = await CreateConnectionAsync();
        await using var provider = CreateProvider(connection, clock, failDomainEvent: false, delivery);
        await using var scope = provider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TestDbContext>();
        await dbContext.Database.EnsureCreatedAsync();

        var eventId = Guid.NewGuid();
        var outbox = scope.ServiceProvider.GetRequiredService<IOutbox>();
        var integrationEvent = new TestIntegrationEvent(eventId);
        await outbox.EnqueueAsync(integrationEvent, CancellationToken.None);
        await outbox.EnqueueAsync(integrationEvent, CancellationToken.None);
        await dbContext.SaveChangesAsync();
        dbContext.ChangeTracker.Clear();

        var processor = scope.ServiceProvider.GetRequiredService<OutboxProcessor<TestDbContext>>();
        Assert.Equal(1, await processor.ProcessBatchAsync(CancellationToken.None));

        var pendingMessage = await dbContext.OutboxMessages.AsNoTracking().SingleAsync();
        Assert.Equal(OutboxMessageStatus.Pending, pendingMessage.Status);
        Assert.Equal(1, pendingMessage.AttemptCount);
        Assert.Equal(1, delivery.EffectCount);
        Assert.Equal(1, delivery.AttemptCount);

        clock.SetUtcNow(pendingMessage.NextAttemptAtUtc);
        Assert.Equal(1, await processor.ProcessBatchAsync(CancellationToken.None));

        var processedMessage = await dbContext.OutboxMessages.AsNoTracking().SingleAsync();
        Assert.Equal(OutboxMessageStatus.Processed, processedMessage.Status);
        Assert.Equal(2, processedMessage.AttemptCount);
        Assert.Equal(1, delivery.EffectCount);
        Assert.Equal(2, delivery.AttemptCount);
        Assert.Equal(0, await processor.ProcessBatchAsync(CancellationToken.None));
    }

    private static async Task<SqliteConnection> CreateConnectionAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        return connection;
    }

    private static ServiceProvider CreateProvider(
        SqliteConnection connection,
        MutableTimeProvider clock,
        bool failDomainEvent,
        IdempotentDelivery? delivery = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ICurrentTenant>(new TestCurrentTenant());
        services.AddSingleton<TimeProvider>(clock);
        services.AddSingleton(new DomainEventBehavior(failDomainEvent));
        services.AddSingleton(delivery ?? new IdempotentDelivery(failAfterFirstEffect: false));
        services.AddScoped<IDomainEventDispatcher, DomainEventDispatcher>();
        services.AddScoped<IIntegrationEventDispatcher, IntegrationEventDispatcher>();
        services.AddScoped<IOutbox, EfOutbox<TestDbContext>>();
        services.AddDomainEventHandler<TestDomainEvent, TestDomainEventHandler>();
        services.AddIntegrationEventHandler<TestIntegrationEvent, TestIntegrationEventHandler>();
        services.AddScoped<OutboxProcessor<TestDbContext>>();
        services.AddDbContext<TestDbContext>(options => options.UseSqlite(connection));
        return services.BuildServiceProvider(validateScopes: true);
    }

    private sealed class TestDbContext(
        DbContextOptions<TestDbContext> options,
        ICurrentTenant currentTenant,
        IDomainEventDispatcher domainEventDispatcher)
        : ModuleDbContext(options, currentTenant, domainEventDispatcher)
    {
        protected override string SchemaName => "test";

        public DbSet<TestAggregate> Aggregates => Set<TestAggregate>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<TestAggregate>(entity =>
            {
                entity.ToTable("Aggregates");
                entity.HasKey(aggregate => aggregate.Id);
            });
            base.OnModelCreating(modelBuilder);

            if (Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
            {
                var dateTimeOffsetConverter = new ValueConverter<DateTimeOffset, long>(
                    value => value.UtcDateTime.Ticks,
                    ticks => new DateTimeOffset(ticks, TimeSpan.Zero));
                var nullableDateTimeOffsetConverter = new ValueConverter<DateTimeOffset?, long?>(
                    value => value.HasValue ? value.Value.UtcDateTime.Ticks : null,
                    ticks => ticks.HasValue ? new DateTimeOffset(ticks.Value, TimeSpan.Zero) : null);

                modelBuilder.Entity<OutboxMessage>(entity =>
                {
                    entity.Property(message => message.CreatedAtUtc).HasConversion(dateTimeOffsetConverter);
                    entity.Property(message => message.NextAttemptAtUtc).HasConversion(dateTimeOffsetConverter);
                    entity.Property(message => message.LockedUntilUtc).HasConversion(nullableDateTimeOffsetConverter);
                    entity.Property(message => message.ProcessedAtUtc).HasConversion(nullableDateTimeOffsetConverter);
                });
            }
        }
    }

    private sealed class TestAggregate : AggregateRoot<Guid>
    {
        private TestAggregate()
        {
        }

        public TestAggregate(Guid id) : base(id)
        {
            var domainEvent = new TestDomainEvent(Guid.NewGuid());
            EventId = domainEvent.EventId;
            AddDomainEvent(domainEvent);
        }

        public Guid EventId { get; private set; }
    }

    private sealed record TestDomainEvent(Guid EventId) : IDomainEvent;

    private sealed record TestIntegrationEvent(Guid EventId) : IIntegrationEvent;

    private sealed class TestDomainEventHandler(
        IOutbox outbox,
        DomainEventBehavior behavior) : IDomainEventHandler<TestDomainEvent>
    {
        public Task Handle(TestDomainEvent domainEvent, CancellationToken cancellationToken)
        {
            if (behavior.Fail)
            {
                throw new InvalidOperationException("Simulated domain event dispatch failure.");
            }

            return outbox.EnqueueAsync(new TestIntegrationEvent(domainEvent.EventId), cancellationToken);
        }
    }

    private sealed class TestIntegrationEventHandler(IdempotentDelivery delivery)
        : IIntegrationEventHandler<TestIntegrationEvent>
    {
        public Task Handle(TestIntegrationEvent integrationEvent, CancellationToken cancellationToken) =>
            delivery.DeliverAsync(integrationEvent, cancellationToken);
    }

    private sealed class IdempotentDelivery(bool failAfterFirstEffect)
    {
        private readonly HashSet<Guid> _delivered = [];

        public int AttemptCount { get; private set; }
        public int EffectCount => _delivered.Count;

        public Task DeliverAsync(TestIntegrationEvent integrationEvent, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AttemptCount++;
            _delivered.Add(integrationEvent.EventId);

            if (failAfterFirstEffect && AttemptCount == 1)
            {
                throw new InvalidOperationException("Simulated transient delivery failure.");
            }

            return Task.CompletedTask;
        }
    }

    private sealed record DomainEventBehavior(bool Fail);

    private sealed class TestCurrentTenant : ICurrentTenant
    {
        public Guid? TenantId => null;
    }

    private sealed class MutableTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void SetUtcNow(DateTimeOffset now) => _now = now;
    }
}
