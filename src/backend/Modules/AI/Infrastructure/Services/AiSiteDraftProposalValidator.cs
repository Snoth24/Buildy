using Buildy.Modules.AI.Application.Contracts;

namespace Buildy.Modules.AI.Infrastructure.Services;

internal static class AiSiteDraftProposalValidator
{
    private const int MaxPages = 8;
    private const int MaxSectionsPerPage = 20;
    private const int MaxPropsPerSection = 24;
    private const int MaxPropertyLength = 4000;
    private static readonly HashSet<string> AllowedTypes = new(SectionTypes.All, StringComparer.Ordinal);

    public static void Validate(AiSiteDraftProposal proposal)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        RequireText(proposal.BusinessName, 150, nameof(proposal.BusinessName));
        RequireText(proposal.BusinessType, 100, nameof(proposal.BusinessType));

        if (proposal.Pages is null || proposal.Pages.Count is 0 or > MaxPages)
        {
            throw InvalidOutput("The provider must return between one and eight pages.");
        }

        var slugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var page in proposal.Pages)
        {
            if (page is null)
            {
                throw InvalidOutput("The provider returned an empty page.");
            }

            ValidateSlug(page.Slug);
            if (!slugs.Add(page.Slug))
            {
                throw InvalidOutput("The provider returned duplicate page slugs.");
            }

            RequireText(page.Title, 120, nameof(page.Title));
            if (page.Sections is null || page.Sections.Count is 0 or > MaxSectionsPerPage)
            {
                throw InvalidOutput("Each page must contain between one and twenty sections.");
            }

            foreach (var section in page.Sections)
            {
                if (section is null || !AllowedTypes.Contains(section.Type))
                {
                    throw InvalidOutput("The provider returned an unsupported section type.");
                }

                RequireOptionalText(section.Title, 120, nameof(section.Title));
                RequireOptionalText(section.Body, MaxPropertyLength, nameof(section.Body));
                ValidateProps(section.Props);
            }

            ValidateSeo(page.Seo);
        }

        ValidateSeo(proposal.Seo);
        ArgumentNullException.ThrowIfNull(proposal.Palette);
        ValidateColor(proposal.Palette.Primary, nameof(proposal.Palette.Primary));
        ValidateColor(proposal.Palette.Secondary, nameof(proposal.Palette.Secondary));
        ValidateColor(proposal.Palette.Accent, nameof(proposal.Palette.Accent));
        ValidateColor(proposal.Palette.Background, nameof(proposal.Palette.Background));
        ValidateColor(proposal.Palette.Text, nameof(proposal.Palette.Text));
        RequireOptionalText(proposal.DesignNotes, 1000, nameof(proposal.DesignNotes));
    }

    private static void ValidateSeo(AiSeoProposal? seo)
    {
        if (seo is null)
        {
            return;
        }

        RequireOptionalText(seo.Title, 70, nameof(seo.Title));
        RequireOptionalText(seo.Description, 320, nameof(seo.Description));
        if (seo.Keywords is { Count: > 12 })
        {
            throw InvalidOutput("SEO keywords cannot contain more than twelve entries.");
        }

        if (seo.Keywords is not null)
        {
            foreach (var keyword in seo.Keywords)
            {
                RequireText(keyword, 80, nameof(seo.Keywords));
            }
        }
    }

    private static void ValidateProps(IReadOnlyDictionary<string, string>? props)
    {
        if (props is null)
        {
            return;
        }

        if (props.Count > MaxPropsPerSection)
        {
            throw InvalidOutput("A section cannot contain more than twenty-four properties.");
        }

        foreach (var (key, value) in props)
        {
            RequireText(key, 80, nameof(props));
            if (value is null || value.Length > MaxPropertyLength)
            {
                throw InvalidOutput("A section property is missing or exceeds its maximum length.");
            }

            EnsurePlainText(value, nameof(props));
            var isLinkProperty = key.Equals("href", StringComparison.OrdinalIgnoreCase) ||
                                 key.Equals("link", StringComparison.OrdinalIgnoreCase) ||
                                 key.EndsWith("url", StringComparison.OrdinalIgnoreCase);
            if (value.Length > 0 && isLinkProperty && !IsSafeLink(value))
            {
                throw InvalidOutput("Section links must use a safe relative path or an allowed URL scheme.");
            }
        }
    }

    private static bool IsSafeLink(string value)
    {
        if (value.StartsWith('#') ||
            (value.StartsWith('/') && !value.StartsWith("//", StringComparison.Ordinal)))
        {
            return true;
        }

        return Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
               uri.Scheme is "http" or "https" or "mailto" or "tel";
    }

    private static void ValidateSlug(string slug)
    {
        if (string.IsNullOrWhiteSpace(slug) ||
            slug.Length > 80 ||
            slug[0] == '-' ||
            slug[^1] == '-' ||
            slug.Any(character => !(character is >= 'a' and <= 'z' or >= '0' and <= '9' or '-')))
        {
            throw InvalidOutput("Page slugs must be lowercase URL-safe values.");
        }
    }

    private static void ValidateColor(string color, string propertyName)
    {
        if (color is null ||
            color.Length != 7 ||
            color[0] != '#' ||
            color.Skip(1).Any(character => !Uri.IsHexDigit(character)))
        {
            throw InvalidOutput($"{propertyName} must be a six-digit hexadecimal color.");
        }
    }

    private static void RequireText(string value, int maximumLength, string propertyName)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maximumLength)
        {
            throw InvalidOutput($"{propertyName} is empty or exceeds its maximum length.");
        }

        EnsurePlainText(value, propertyName);
    }

    private static void RequireOptionalText(string? value, int maximumLength, string propertyName)
    {
        if (value is null)
        {
            return;
        }

        if (value.Length > maximumLength)
        {
            throw InvalidOutput($"{propertyName} exceeds its maximum length.");
        }

        EnsurePlainText(value, propertyName);
    }

    private static void EnsurePlainText(string value, string propertyName)
    {
        if (value.Contains('<') ||
            value.Contains('>') ||
            value.Any(character =>
                char.IsControl(character) &&
                character is not '\r' and not '\n' and not '\t'))
        {
            throw InvalidOutput($"{propertyName} must contain plain text, not markup or control characters.");
        }
    }

    private static InvalidOperationException InvalidOutput(string detail) =>
        new($"The configured AI provider returned an invalid draft: {detail}");
}
