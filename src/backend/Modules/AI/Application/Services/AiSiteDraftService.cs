using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.Modules.AI.Application.Contracts;

namespace Buildy.Modules.AI.Application.Services;

public sealed class AiSiteDraftService(
    IAiSiteDraftGenerator generator,
    IPlanLimitService planLimitService,
    IAuditLogger auditLogger,
    TimeProvider timeProvider) : IAiSiteDraftService
{
    public async Task<AiSiteDraftGenerationResult> GenerateAsync(
        AiSiteDraftRequest request,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var check = await planLimitService.CheckAsync(PlanLimit.AiGenerationsPerMonth, ct: ct);
        if (!check.Allowed)
        {
            return new AiSiteDraftGenerationResult(
                null,
                new AiGenerationLimit(check.Current, check.Max, check.Reason));
        }

        var proposal = await generator.GenerateAsync(request, ct);
        await planLimitService.RegisterUsageAsync(PlanLimit.AiGenerationsPerMonth, 1, ct);
        await auditLogger.LogAsync(
            new AuditEntry(
                AuditActions.AiDraftGenerated,
                "AiSiteDraft",
                null,
                new Dictionary<string, string>
                {
                    ["pageCount"] = proposal.Pages.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["sectionCount"] = proposal.Pages.Sum(page => page.Sections.Count)
                        .ToString(System.Globalization.CultureInfo.InvariantCulture)
                }),
            ct);

        return new AiSiteDraftGenerationResult(proposal, null);
    }

    public async Task<AiUsageSummary> GetUsageAsync(CancellationToken ct)
    {
        var check = await planLimitService.CheckAsync(
            PlanLimit.AiGenerationsPerMonth,
            requested: 0,
            ct: ct);
        var now = timeProvider.GetUtcNow();
        var resetsAt = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero)
            .AddMonths(1);

        return new AiUsageSummary(
            check.Current,
            check.Max,
            Math.Max(0, check.Max - check.Current),
            resetsAt);
    }
}
