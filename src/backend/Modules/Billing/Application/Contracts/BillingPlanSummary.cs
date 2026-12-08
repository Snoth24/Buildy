using Buildy.BuildingBlocks.Application.Contracts;

namespace Buildy.Modules.Billing.Application.Contracts;

/// <summary>Describes a plan and its monthly limits.</summary>
public sealed record BillingPlanSummary(
    Guid Id,
    string Code,
    string Name,
    long MonthlyPriceMinorUnits,
    string Currency,
    IReadOnlyDictionary<PlanLimit, int> Limits);
