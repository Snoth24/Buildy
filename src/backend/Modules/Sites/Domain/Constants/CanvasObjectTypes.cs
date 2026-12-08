namespace Buildy.Modules.Sites.Domain.Constants;

/// <summary>
/// Object types that can be placed on a <see cref="SectionTypes.Canvas"/> section (Stencils).
/// Each one renders as fixed, semantic markup: the client never sends HTML or CSS.
/// </summary>
public static class CanvasObjectTypes
{
    public const string Rectangle = "rectangle";
    public const string Note = "note";
    public const string Text = "text";
    public const string Label = "label";
    public const string Link = "link";
    public const string Heading = "heading";
    public const string Button = "button";
    public const string Select = "select";
    public const string Checkbox = "checkbox";
    public const string Radio = "radio";
    public const string TextArea = "textarea";
    public const string TextInput = "text-input";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        Rectangle, Note, Text, Label, Link, Heading, Button, Select, Checkbox, Radio, TextArea, TextInput
    };

    /// <summary>Types that show a text (label, caption, placeholder…).</summary>
    public static readonly IReadOnlySet<string> WithText = new HashSet<string>(StringComparer.Ordinal)
    {
        Note, Text, Label, Link, Heading, Button, Select, Checkbox, Radio, TextArea, TextInput
    };

    /// <summary>Types that may carry a link.</summary>
    public static readonly IReadOnlySet<string> WithHref = new HashSet<string>(StringComparer.Ordinal) { Link, Button };

    /// <summary>Types with a list of options.</summary>
    public static readonly IReadOnlySet<string> WithOptions = new HashSet<string>(StringComparer.Ordinal) { Select, Radio };

    /// <summary>Types with a checked state.</summary>
    public static readonly IReadOnlySet<string> WithChecked = new HashSet<string>(StringComparer.Ordinal) { Checkbox, Radio };

    public static bool IsValid(string? type) => type is not null && All.Contains(type);
}
