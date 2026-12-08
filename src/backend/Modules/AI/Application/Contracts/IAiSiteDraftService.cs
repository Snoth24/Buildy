namespace Buildy.Modules.AI.Application.Contracts;

public interface IAiSiteDraftService
{
    Task<AiSiteDraftGenerationResult> GenerateAsync(
        AiSiteDraftRequest request,
        CancellationToken ct);

    Task<AiUsageSummary> GetUsageAsync(CancellationToken ct);
}
