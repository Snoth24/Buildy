namespace Buildy.Modules.AI.Application.Contracts;

public interface IAiProvider
{
    Task<AiSiteDraftProposal> GenerateSiteDraftAsync(
        AiSiteDraftRequest request,
        CancellationToken ct);
}
