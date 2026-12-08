namespace Buildy.BuildingBlocks.SharedKernel.Domain;

public abstract class Entity<TId>
    where TId : notnull
{
    protected Entity()
    {
    }

    protected Entity(TId id)
    {
        ArgumentNullException.ThrowIfNull(id);
        Id = id;
    }

    public TId Id { get; protected set; } = default!;
}
