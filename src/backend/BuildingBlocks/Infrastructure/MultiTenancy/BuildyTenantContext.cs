using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Microsoft.AspNetCore.Http;

namespace Buildy.BuildingBlocks.Infrastructure.MultiTenancy;

public sealed class BuildyTenantContext(IHttpContextAccessor httpContextAccessor)
    : ITenantContext, ITenantContextSetter
{
    private Guid? _tenantId;

    public Guid TenantId => ResolveTenantId() ?? Guid.Empty;

    public bool IsResolved => ResolveTenantId().HasValue;

    public void Set(Guid tenantId)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("A tenant ID cannot be empty.", nameof(tenantId));
        }

        var claimTenantId = ReadClaimTenantId();
        if (claimTenantId is Guid claimId && claimId != tenantId)
        {
            throw new InvalidOperationException("The resolved tenant does not match the authenticated tenant.");
        }

        if (_tenantId is Guid currentTenantId && currentTenantId != tenantId)
        {
            throw new InvalidOperationException("The tenant context cannot be changed after resolution.");
        }

        _tenantId = tenantId;
    }

    private Guid? ResolveTenantId()
    {
        if (_tenantId is Guid tenantId)
        {
            return tenantId;
        }

        _tenantId = ReadClaimTenantId();
        return _tenantId;
    }

    private Guid? ReadClaimTenantId()
    {
        var claimValue = httpContextAccessor.HttpContext?.User
            .FindFirst(TenantClaimTypes.TenantId)?.Value;

        if (claimValue is null)
        {
            return null;
        }

        if (Guid.TryParse(claimValue, out var tenantId) && tenantId != Guid.Empty)
        {
            return tenantId;
        }

        throw new InvalidOperationException("The tenant ID claim must be a non-empty GUID.");
    }
}
