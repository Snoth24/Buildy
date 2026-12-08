namespace Buildy.BuildingBlocks.Domain.MultiTenancy;

public interface ICurrentTenant
{
    Guid? TenantId { get; }
}
