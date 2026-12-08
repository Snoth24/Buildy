namespace Buildy.Modules.AI.Application.Contracts;

/// <summary>The result of attempting to generate an AI draft.</summary>
public sealed record AiSiteDraftGenerationResult(
    AiSiteDraftProposal? Proposal,
    AiGenerationLimit? Limit)
{
    public bool Succeeded => Proposal is not null;
}

/// <summary>Consumption details returned when the tenant has reached its AI limit.</summary>
public sealed record AiGenerationLimit(
    int Current,
    int Maximum,
    string? Reason);
