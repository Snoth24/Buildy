namespace Buildy.BuildingBlocks.Application.Contracts;

public interface IPlanLimitService
{
    Task<PlanCheckResult> CheckAsync(
        PlanLimit limit,
        int requested = 1,
        CancellationToken ct = default);

    Task RegisterUsageAsync(
        PlanLimit limit,
        int amount,
        CancellationToken ct = default);

    Task ReleaseUsageAsync(
        PlanLimit limit,
        int amount,
        DateTimeOffset consumedAtUtc,
        CancellationToken ct = default) =>
        RegisterUsageAsync(limit, -amount, ct);

    Task<PlanCheckResult> CheckScopedAsync(
        PlanLimit limit,
        string scopeKey,
        int requested = 1,
        CancellationToken ct = default) =>
        CheckAsync(limit, requested, ct);

    Task RegisterScopedUsageAsync(
        PlanLimit limit,
        string scopeKey,
        int amount,
        CancellationToken ct = default) =>
        RegisterUsageAsync(limit, amount, ct);
}
