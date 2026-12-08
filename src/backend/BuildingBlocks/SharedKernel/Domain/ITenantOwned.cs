namespace Buildy.BuildingBlocks.SharedKernel.Domain;

public interface ITenantOwned
{
    Guid TenantId { get; }
}
