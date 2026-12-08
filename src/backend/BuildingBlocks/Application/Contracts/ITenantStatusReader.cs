namespace Buildy.BuildingBlocks.Application.Contracts;

/// <summary>
/// Platform status of a tenant, for modules that must stop serving a suspended tenant (SA-03).
/// Implemented by Identity; reads are cached for a short time and invalidated on every change.
/// A tenant that does not exist is reported as not suspended: the caller's own lookup decides.
/// </summary>
public interface ITenantStatusReader
{
    Task<bool> IsSuspendedAsync(Guid tenantId, CancellationToken ct = default);
}
