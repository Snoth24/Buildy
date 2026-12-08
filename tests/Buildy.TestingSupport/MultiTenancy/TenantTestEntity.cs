using Buildy.BuildingBlocks.SharedKernel.Domain;

namespace Buildy.TestingSupport.MultiTenancy;

public sealed class TenantTestEntity : ITenantOwned
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public string Name { get; set; } = string.Empty;
}
