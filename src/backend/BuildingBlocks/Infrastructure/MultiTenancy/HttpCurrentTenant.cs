using Buildy.BuildingBlocks.Domain.MultiTenancy;

namespace Buildy.BuildingBlocks.Infrastructure.MultiTenancy;

public sealed class HttpCurrentTenant(ITenantContext tenantContext) : ICurrentTenant
{
    public Guid? TenantId => tenantContext.IsResolved ? tenantContext.TenantId : null;
}
