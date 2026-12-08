namespace Buildy.BuildingBlocks.Application.Contracts;

public enum PlanLimit
{
    Websites,
    PagesPerWebsite,
    StorageMb,
    CustomDomains,
    AiGenerationsPerMonth,
    LeadsPerMonth,

    /// <summary>
    /// Free-form canvas objects (Stencils) saved in one website, across all its pages. Counted per
    /// website with the scoped API (scope = website id). A plan without a configured value does not
    /// limit it.
    /// </summary>
    ObjectsPerWebsite
}
