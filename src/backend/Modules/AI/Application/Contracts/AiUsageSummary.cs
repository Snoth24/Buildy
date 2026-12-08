namespace Buildy.Modules.AI.Application.Contracts;

/// <summary>Monthly AI generation consumption for the authenticated tenant.</summary>
public sealed record AiUsageSummary(
    int Current,
    int Maximum,
    int Remaining,
    DateTimeOffset ResetsAt);
