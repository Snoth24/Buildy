using System.ComponentModel.DataAnnotations;

namespace Buildy.Modules.AI.Application.Contracts;

/// <summary>Describes a business for which Laby AI should propose a website draft.</summary>
public sealed record AiSiteDraftRequest(
    [property: Required, StringLength(2000, MinimumLength = 20)] string BusinessDescription,
    [property: Required, StringLength(10, MinimumLength = 2)] string Language = "es",
    [property: StringLength(100)] string? Tone = null);
