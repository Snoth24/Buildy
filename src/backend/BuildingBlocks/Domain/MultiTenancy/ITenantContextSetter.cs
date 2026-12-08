namespace Buildy.BuildingBlocks.Domain.MultiTenancy;

public interface ITenantContextSetter
{
    void Set(Guid tenantId);
}
