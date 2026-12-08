namespace Buildy.BuildingBlocks.Application.Contracts;

/// <param name="Max"><see cref="int.MaxValue"/> when the plan does not limit <paramref name="Limit"/>.</param>
/// <param name="PlanName">Display name of the plan the check used, when the provider knows it.</param>
public sealed record PlanCheckResult(
    bool Allowed,
    PlanLimit Limit,
    int Current,
    int Max,
    string? Reason,
    string? PlanName = null);
