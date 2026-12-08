using System.Linq.Expressions;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Buildy.BuildingBlocks.Infrastructure.Persistence;

public static class TenantPersistenceConventions
{
    public static void ApplyQueryFilters(
        ModelBuilder modelBuilder,
        object dbContext,
        string currentTenantIdPropertyName)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentException.ThrowIfNullOrWhiteSpace(currentTenantIdPropertyName);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes()
                     .Where(entity => typeof(ITenantOwned).IsAssignableFrom(entity.ClrType)))
        {
            var entity = Expression.Parameter(entityType.ClrType, "entity");
            var tenantEntity = Expression.Convert(entity, typeof(ITenantOwned));
            var entityTenantId = Expression.Property(tenantEntity, nameof(ITenantOwned.TenantId));
            var nullableEntityTenantId = Expression.Convert(entityTenantId, typeof(Guid?));
            var currentTenantId = Expression.Property(
                Expression.Constant(dbContext),
                currentTenantIdPropertyName);
            var filter = Expression.Lambda(
                Expression.Equal(nullableEntityTenantId, currentTenantId),
                entity);

            modelBuilder.Entity(entityType.ClrType).HasQueryFilter(filter);
        }
    }

    public static void ValidateWrites(ChangeTracker changeTracker, Guid? currentTenantId)
    {
        ArgumentNullException.ThrowIfNull(changeTracker);

        foreach (var entry in changeTracker.Entries<ITenantOwned>()
                     .Where(IsWriteOperation))
        {
            if (currentTenantId is null || currentTenantId == Guid.Empty)
            {
                throw new InvalidOperationException(
                    "A resolved tenant is required to write tenant-scoped entities.");
            }

            var tenantIdProperty = entry.Property<Guid>(nameof(ITenantOwned.TenantId));
            if (entry.State == EntityState.Added)
            {
                if (tenantIdProperty.CurrentValue == Guid.Empty)
                {
                    tenantIdProperty.CurrentValue = currentTenantId.Value;
                }
                else if (tenantIdProperty.CurrentValue != currentTenantId.Value)
                {
                    throw new InvalidOperationException(
                        "Tenant-scoped entities can only be written by their owning tenant.");
                }
            }
            else if (entry.Entity.TenantId != currentTenantId.Value)
            {
                throw new InvalidOperationException(
                    "Tenant-scoped entities can only be written by their owning tenant.");
            }
            else if (entry.State == EntityState.Modified &&
                     tenantIdProperty.OriginalValue is Guid originalTenantId &&
                     originalTenantId != currentTenantId.Value)
            {
                throw new InvalidOperationException("An entity's tenant ID cannot be changed.");
            }
        }
    }

    private static bool IsWriteOperation(EntityEntry<ITenantOwned> entry) =>
        entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted;
}
