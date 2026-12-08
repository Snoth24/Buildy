using Buildy.Modules.AI.Application.Contracts;

namespace Buildy.Modules.AI.Infrastructure.Services;

public sealed class AiSiteDraftGenerator(IAiProvider provider) : IAiSiteDraftGenerator
{
    public async Task<AiSiteDraftProposal> GenerateAsync(
        AiSiteDraftRequest request,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var proposal = await provider.GenerateSiteDraftAsync(request, ct);
        AiSiteDraftProposalValidator.Validate(proposal);
        return proposal;
    }
}
