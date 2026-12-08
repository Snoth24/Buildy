namespace Buildy.Modules.AI.Application.Contracts;

/// <summary>A proposed website structure and content; it is not persisted or published.</summary>
public sealed record AiSiteDraftProposal(
    string BusinessName,
    string BusinessType,
    IReadOnlyList<AiPageProposal> Pages,
    AiSeoProposal Seo,
    AiPaletteProposal Palette,
    string? DesignNotes);

/// <summary>A page included in an AI-generated website proposal.</summary>
public sealed record AiPageProposal(
    string Slug,
    string Title,
    IReadOnlyList<AiSectionProposal> Sections,
    AiSeoProposal? Seo);

/// <summary>A section using one of the supported Buildy section types.</summary>
public sealed record AiSectionProposal(
    string Type,
    string? Title,
    string? Body,
    IReadOnlyDictionary<string, string>? Props);

/// <summary>Search metadata suggested for a page or website.</summary>
public sealed record AiSeoProposal(
    string? Title,
    string? Description,
    IReadOnlyList<string>? Keywords);

/// <summary>A suggested set of accessible website colors.</summary>
public sealed record AiPaletteProposal(
    string Primary,
    string Secondary,
    string Accent,
    string Background,
    string Text);
