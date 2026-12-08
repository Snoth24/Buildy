namespace Buildy.Modules.Sites.Domain.Constants;

/// <summary>
/// Canonical section types shared across Sites and Laby AI (Section 3.10), plus the free-form
/// <see cref="Canvas"/> section of the Stencils editor.
/// </summary>
public static class SectionTypes
{
    public const string Hero = "hero";
    public const string About = "about";
    public const string Services = "services";
    public const string Gallery = "gallery";
    public const string Testimonials = "testimonials";
    public const string Contact = "contact";
    public const string Form = "form";
    public const string Cta = "cta";
    public const string Whatsapp = "whatsapp";
    public const string Text = "text";
    public const string Image = "image";
    public const string Footer = "footer";

    /// <summary>
    /// Free-form canvas: positioned objects (Stencils) inside one section of the page flow. Its props
    /// are validated by Application/Content/CanvasContent; the objects count against ObjectsPerWebsite.
    /// </summary>
    public const string Canvas = "canvas";

    /// <summary>The §3.10 section types: what templates and Laby AI may produce.</summary>
    public static readonly IReadOnlySet<string> Generated = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        Hero, About, Services, Gallery, Testimonials, Contact, Form, Cta, Whatsapp, Text, Image, Footer
    };

    /// <summary>Every type a page may contain (editor).</summary>
    public static readonly IReadOnlySet<string> All = new HashSet<string>(Generated, StringComparer.OrdinalIgnoreCase)
    {
        Canvas
    };

    public static bool IsValid(string? type) => !string.IsNullOrWhiteSpace(type) && All.Contains(type);

    /// <summary>True for the types templates and Laby AI may produce (never <see cref="Canvas"/>).</summary>
    public static bool IsGenerated(string? type) => !string.IsNullOrWhiteSpace(type) && Generated.Contains(type);
}
