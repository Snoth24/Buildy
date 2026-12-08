using Buildy.BuildingBlocks.Application.Contracts;

namespace Buildy.Modules.Sites.Persistence.Tests;

/// <summary>Plan limits that allow everything, for tests that are not about quotas.</summary>
internal sealed class NoPlanLimits : IPlanLimitService
{
    public Task<PlanCheckResult> CheckAsync(PlanLimit limit, int requested = 1, CancellationToken ct = default) =>
        Task.FromResult(new PlanCheckResult(true, limit, 0, int.MaxValue, null));

    public Task RegisterUsageAsync(PlanLimit limit, int amount, CancellationToken ct = default) => Task.CompletedTask;
}
