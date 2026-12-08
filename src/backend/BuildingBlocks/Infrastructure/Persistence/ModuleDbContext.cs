using Buildy.BuildingBlocks.Application.Events;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Infrastructure.Persistence.Outbox;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Buildy.BuildingBlocks.Infrastructure.Persistence;

public abstract class ModuleDbContext(
    DbContextOptions options,
    ICurrentTenant currentTenant,
    IDomainEventDispatcher domainEventDispatcher) : DbContext(options)
{
    private readonly ICurrentTenant _currentTenant = currentTenant;
    private readonly IDomainEventDispatcher _domainEventDispatcher = domainEventDispatcher;

    protected abstract string SchemaName { get; }

    public Guid? CurrentTenantId => _currentTenant.TenantId;

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema(SchemaName);

        modelBuilder.Entity<OutboxMessage>(entity =>
        {
            entity.ToTable("OutboxMessages");
            entity.HasKey(message => message.Id);
            entity.Property(message => message.Id).ValueGeneratedNever();
            entity.Property(message => message.EventType).HasMaxLength(512).IsRequired();
            entity.Property(message => message.Payload).IsRequired();
            entity.Property(message => message.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(message => message.LastError).HasMaxLength(200);
            entity.HasIndex(message => new
            {
                message.Status,
                message.NextAttemptAtUtc,
                message.CreatedAtUtc
            });
        });

        TenantPersistenceConventions.ApplyQueryFilters(modelBuilder, this, nameof(CurrentTenantId));
    }

    public override int SaveChanges() =>
        SaveChanges(acceptAllChangesOnSuccess: true);

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        SaveChangesAsync(acceptAllChangesOnSuccess, CancellationToken.None)
            .ConfigureAwait(false)
            .GetAwaiter()
            .GetResult();

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        SaveChangesAsync(
            acceptAllChangesOnSuccess: true,
            cancellationToken: cancellationToken);

    public override async Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        TenantPersistenceConventions.ValidateWrites(ChangeTracker, _currentTenant.TenantId);

        var aggregates = ChangeTracker.Entries()
            .Select(entry => entry.Entity)
            .OfType<IHasDomainEvents>()
            .Where(aggregate => aggregate.DomainEvents.Count > 0)
            .ToArray();
        var domainEvents = aggregates
            .SelectMany(aggregate => aggregate.DomainEvents)
            .ToArray();

        if (domainEvents.Length == 0)
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken)
                .ConfigureAwait(false);
        }

        var initialStates = ChangeTracker.Entries()
            .ToDictionary(entry => entry.Entity, entry => entry.State, ReferenceEqualityComparer.Instance);
        var initialEntities = new HashSet<object>(initialStates.Keys, ReferenceEqualityComparer.Instance);
        await using var transaction = Database.IsRelational() && Database.CurrentTransaction is null
            ? await Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false)
            : null;

        try
        {
            var affectedRows = await base.SaveChangesAsync(
                    acceptAllChangesOnSuccess: false,
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            await _domainEventDispatcher.DispatchAsync(domainEvents, cancellationToken)
                .ConfigureAwait(false);

            foreach (var (entity, state) in initialStates)
            {
                if (state is EntityState.Added or EntityState.Modified)
                {
                    var entry = Entry(entity);
                    entry.OriginalValues.SetValues(entry.CurrentValues);
                    entry.State = EntityState.Unchanged;
                }
                else if (state == EntityState.Deleted)
                {
                    Entry(entity).State = EntityState.Detached;
                }
            }

            affectedRows += await base.SaveChangesAsync(
                    acceptAllChangesOnSuccess: false,
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }

            if (acceptAllChangesOnSuccess)
            {
                ChangeTracker.AcceptAllChanges();
                foreach (var aggregate in aggregates)
                {
                    aggregate.ClearDomainEvents();
                }
            }
            else
            {
                RestoreInitialStates(initialStates);
            }

            return affectedRows;
        }
        catch
        {
            foreach (var entry in ChangeTracker.Entries()
                         .Where(entry => !initialEntities.Contains(entry.Entity))
                         .ToArray())
            {
                entry.State = EntityState.Detached;
            }

            RestoreInitialStates(initialStates);
            throw;
        }
    }

    private void RestoreInitialStates(IReadOnlyDictionary<object, EntityState> initialStates)
    {
        foreach (var (entity, state) in initialStates)
        {
            Entry(entity).State = state;
        }
    }
}
