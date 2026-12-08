namespace Buildy.Modules.AI.Application.Contracts;

public interface IAiSiteDraftGenerator
{
    Task<AiSiteDraftProposal> GenerateAsync(
        AiSiteDraftRequest request,
        CancellationToken ct);
}
