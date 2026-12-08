using Buildy.BuildingBlocks.Domain.MultiTenancy;

namespace Buildy.TestingSupport.MultiTenancy;

public sealed class TestCurrentTenant(Guid? tenantId) : ICurrentTenant
{
    public Guid? TenantId { get; } = tenantId;
}
