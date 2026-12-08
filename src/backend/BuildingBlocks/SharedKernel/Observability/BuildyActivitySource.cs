using System.Diagnostics;

namespace Buildy.BuildingBlocks.SharedKernel.Observability;

public static class BuildyActivitySource
{
    public const string Name = "Buildy";

    public static ActivitySource Instance { get; } = new(Name);
}
