using Buildy.BuildingBlocks.Application.Contracts;

namespace Buildy.Modules.Billing.Application.Contracts;

public sealed class PlanLimitExceededException(PlanCheckResult checkResult)
    : InvalidOperationException(checkResult.Reason)
{
    public PlanCheckResult CheckResult { get; } = checkResult;
}
