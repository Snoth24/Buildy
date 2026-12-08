using Buildy.BuildingBlocks.Application.Contracts;

namespace Buildy.Modules.Sites.Infrastructure.Services;

/// <summary>
/// Fallback IPlanLimitService registered with TryAddScoped until Billing registers the real quota service (H2).
/// </summary>
internal sealed class UnlimitedPlanLimitFallback : IPlanLimitService
{
    public Task<PlanCheckResult> CheckAsync(
        PlanLimit limit,
        int requested = 1,
        CancellationToken ct = default) =>
        Task.FromResult(new PlanCheckResult(true, limit, 0, int.MaxValue, null));

    public Task RegisterUsageAsync(
        PlanLimit limit,
        int amount,
        CancellationToken ct = default) =>
        Task.CompletedTask;
}
