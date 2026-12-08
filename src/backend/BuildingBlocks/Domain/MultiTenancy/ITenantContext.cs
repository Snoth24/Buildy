namespace Buildy.BuildingBlocks.Domain.MultiTenancy;

public interface ITenantContext
{
    Guid TenantId { get; }

    bool IsResolved { get; }
}
