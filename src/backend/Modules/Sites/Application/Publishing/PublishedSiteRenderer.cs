using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text.Unicode;
using Buildy.Modules.Sites.Application.Content;
using Buildy.Modules.Sites.Domain.Constants;

namespace Buildy.Modules.Sites.Application.Publishing;

/// <summary>
/// Renders a published page to static HTML, without scripts. Every text is HTML-encoded and every
/// URL, color and style value goes through an allow-list, so stored content can never inject markup
/// (Tarea 11 / 15). The response is served with a CSP that forbids scripts.
/// </summary>
public static partial class PublishedSiteRenderer
{
    /// <summary>Content-Security-Policy sent with every public page.</summary>
    public const string ContentSecurityPolicy =
        "default-src 'none'; img-src 'self' https: data:; style-src 'unsafe-inline'; base-uri 'none'; form-action 'self'; frame-ancestors 'self'";

    private static readonly HtmlEncoder Html = HtmlEncoder.Create(UnicodeRanges.All);

    /// <param name="host">
    /// The site's primary host (verified custom domain, otherwise the free subdomain): canonical,
    /// Open Graph and sitemap URLs always point to it, whichever host served the request.
    /// </param>
    public static string RenderPage(PublishedSiteSnapshot site, PublishedPage page, string host)
    {
        var siteSeo = site.Seo;
        var title = page.Seo.Title
            ?? (page.IsHome ? Text(siteSeo, "defaultTitle") ?? site.Name : $"{page.Title} | {site.Name}");
        var description = page.Seo.Description ?? Text(siteSeo, "defaultDescription") ?? site.Description ?? string.Empty;
        var keywords = page.Seo.Keywords ?? Keywords(siteSeo);
        var canonical = PageUrl(host, page);
        var noIndex = page.Seo.NoIndex || SiteNoIndex(site);
        var ogImage = AbsoluteImageUrl(host, page.Seo.OgImage ?? Text(siteSeo, "ogImage"));
        var primary = SafeColor(Text(site.GlobalStyles, "primary")) ?? "#4F46E5";

        var sb = new StringBuilder(8 * 1024);
        sb.Append("<!DOCTYPE html><html lang=\"es\"><head><meta charset=\"utf-8\">")
          .Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">")
          .Append("<title>").Append(E(title)).Append("</title>");
        Meta(sb, "description", description);
        Meta(sb, "keywords", keywords);
        Meta(sb, "robots", noIndex ? "noindex, nofollow" : "index, follow");

        sb.Append("<link rel=\"canonical\" href=\"").Append(E(canonical)).Append("\">");
        Property(sb, "og:type", "website");
        Property(sb, "og:site_name", site.Name);
        Property(sb, "og:locale", "es_ES");
        Property(sb, "og:title", title);
        Property(sb, "og:description", description);
        Property(sb, "og:url", canonical);
        Property(sb, "og:image", ogImage);
        Meta(sb, "twitter:card", ogImage is null ? "summary" : "summary_large_image");
        Meta(sb, "twitter:title", title);
        Meta(sb, "twitter:description", description);
        Meta(sb, "twitter:image", ogImage);
        sb.Append("<style>").Append(BaseCss.Replace("{primary}", primary, StringComparison.Ordinal)).Append("</style></head><body>");

        RenderNav(sb, site, page);
        sb.Append("<main>");
        foreach (var section in page.Sections)
        {
            RenderSection(sb, site, page.Id, section);
        }

        sb.Append("</main>");
        RenderFloatingWhatsApp(sb, site.WhatsApp);
        sb.Append("</body></html>");
        return sb.ToString();
    }

    /// <summary>sitemap.xml with every indexable page of the published snapshot.</summary>
    public static string RenderSitemap(PublishedSiteSnapshot site, string host)
    {
        var lastModified = site.PublishedAtUtc.UtcDateTime.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var sb = new StringBuilder(1024);
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n")
          .Append("<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">\n");
        if (!SiteNoIndex(site))
        {
            foreach (var page in site.Pages.Where(p => !p.Seo.NoIndex))
            {
                sb.Append("  <url><loc>").Append(System.Security.SecurityElement.Escape(PageUrl(host, page)))
                  .Append("</loc><lastmod>").Append(lastModified).Append("</lastmod>")
                  .Append("<priority>").Append(page.IsHome ? "1.0" : "0.8").Append("</priority></url>\n");
            }
        }

        sb.Append("</urlset>\n");
        return sb.ToString();
    }

    /// <summary>robots.txt: everything allowed (noindex pages are excluded through their meta tag and the sitemap).</summary>
    public static string RenderRobots(PublishedSiteSnapshot site, string host) =>
        SiteNoIndex(site)
            ? "User-agent: *\nDisallow: /\n"
            : $"User-agent: *\nAllow: /\nDisallow: /api/\n\nSitemap: https://{host}/sitemap.xml\n";

    public static string RenderNotFound(string? siteName)
    {
        var name = string.IsNullOrWhiteSpace(siteName) ? "Sitio no encontrado" : siteName;
        return "<!DOCTYPE html><html lang=\"es\"><head><meta charset=\"utf-8\"><meta name=\"robots\" content=\"noindex\">" +
               "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><title>" + E(name) + "</title>" +
               "<style>body{font-family:system-ui,sans-serif;display:grid;place-items:center;min-height:90vh;color:#334155}</style></head>" +
               "<body><div><h1>Página no encontrada</h1><p>La página que buscas no existe o el sitio no está publicado.</p>" +
               (string.IsNullOrWhiteSpace(siteName) ? string.Empty : "<p><a href=\"/\">Ir al inicio</a></p>") +
               "</div></body></html>";
    }

    private static void RenderNav(StringBuilder sb, PublishedSiteSnapshot site, PublishedPage current)
    {
        sb.Append("<header class=\"nav\"><div class=\"wrap\"><a class=\"brand\" href=\"/\">").Append(E(site.Name)).Append("</a>");
        if (site.Pages.Count > 1)
        {
            sb.Append("<nav>");
            foreach (var p in site.Pages)
            {
                var href = p.IsHome ? "/" : "/" + p.Slug;
                sb.Append("<a href=\"").Append(E(href)).Append('"');
                if (ReferenceEquals(p, current))
                {
                    sb.Append(" aria-current=\"page\"");
                }

                sb.Append('>').Append(E(p.Title)).Append("</a>");
            }

            sb.Append("</nav>");
        }

        sb.Append("</div></header>");
    }

    private static void RenderSection(StringBuilder sb, PublishedSiteSnapshot site, Guid pageId, PublishedSection section)
    {
        var p = section.Props;
        sb.Append("<section class=\"s s-").Append(E(section.Type)).Append('"');
        var style = SectionStyle(section.Styles);
        if (style.Length > 0)
        {
            sb.Append(" style=\"").Append(E(style)).Append('"');
        }

        sb.Append("><div class=\"wrap\">");
        switch (section.Type)
        {
            case SectionTypes.Hero:
                Tag(sb, "span", "badge", Text(p, "badge"));
                Tag(sb, "h1", null, Text(p, "headline"));
                Paragraphs(sb, Text(p, "subheadline"));
                var accent = SafeColor(Text(p, "accentColor"));
                sb.Append("<div class=\"actions\">");
                Button(sb, Text(p, "ctaText"), Text(p, "ctaHref"), accent, primary: true);
                Button(sb, Text(p, "secondaryCtaText"), Text(p, "secondaryCtaHref"), null, primary: false);
                sb.Append("</div>");
                break;
            case SectionTypes.About:
            case SectionTypes.Text:
                Tag(sb, "h2", null, Text(p, "title"));
                Paragraphs(sb, Text(p, "body"));
                Tag(sb, "p", "highlight", Text(p, "highlight"));
                break;
            case SectionTypes.Services:
                Tag(sb, "h2", null, Text(p, "title"));
                Paragraphs(sb, Text(p, "subtitle"));
                sb.Append("<div class=\"grid\">");
                foreach (var item in Items(p))
                {
                    sb.Append("<article class=\"card\">");
                    Tag(sb, "h3", null, Text(item, "title"));
                    Paragraphs(sb, Text(item, "description"));
                    sb.Append("</article>");
                }

                sb.Append("</div>");
                break;
            case SectionTypes.Gallery:
                Tag(sb, "h2", null, Text(p, "title"));
                sb.Append("<div class=\"grid\">");
                foreach (var item in Items(p))
                {
                    Figure(sb, Text(item, "imageUrl"), Text(item, "alt") ?? Text(item, "caption"), Text(item, "caption"));
                }

                sb.Append("</div>");
                break;
            case SectionTypes.Testimonials:
                Tag(sb, "h2", null, Text(p, "title"));
                sb.Append("<div class=\"grid\">");
                foreach (var item in Items(p))
                {
                    sb.Append("<blockquote class=\"card\">");
                    Tag(sb, "p", null, Text(item, "quote"));
                    var author = string.Join(" · ", new[] { Text(item, "author"), Text(item, "role") }.Where(v => !string.IsNullOrWhiteSpace(v)));
                    Tag(sb, "cite", null, author);
                    sb.Append("</blockquote>");
                }

                sb.Append("</div>");
                break;
            case SectionTypes.Contact:
                Tag(sb, "h2", null, Text(p, "title"));
                sb.Append("<ul class=\"contact\">");
                Li(sb, Text(p, "address"), null);
                Li(sb, Text(p, "phone"), PhoneHref(Text(p, "phone")));
                Li(sb, Text(p, "email"), EmailHref(Text(p, "email")));
                Li(sb, Text(p, "hours"), null);
                sb.Append("</ul>");
                break;
            case SectionTypes.Form:
                Tag(sb, "h2", null, Text(p, "title"));
                Paragraphs(sb, Text(p, "subtitle"));
                RenderForm(sb, site.WebsiteId, pageId, section);
                break;
            case SectionTypes.Cta:
                Tag(sb, "h2", null, Text(p, "title"));
                Paragraphs(sb, Text(p, "body"));
                sb.Append("<div class=\"actions\">");
                Button(sb, Text(p, "buttonText"), Text(p, "buttonHref"), null, primary: true);
                sb.Append("</div>");
                break;
            case SectionTypes.Whatsapp:
                Tag(sb, "h2", null, Text(p, "title"));
                Paragraphs(sb, Text(p, "body"));
                if (WhatsAppHref(Text(p, "phoneNumber"), Text(p, "message")) is { } wa)
                {
                    sb.Append("<div class=\"actions\">");
                    Button(sb, Text(p, "buttonText") ?? "Escríbenos por WhatsApp", wa, "#25D366", primary: true);
                    sb.Append("</div>");
                }

                break;
            case SectionTypes.Image:
                Tag(sb, "h2", null, Text(p, "title"));
                Figure(sb, Text(p, "imageUrl"), Text(p, "alt") ?? Text(p, "caption"), Text(p, "caption"));
                break;
            case SectionTypes.Footer:
                sb.Append("<div class=\"footer\">");
                Tag(sb, "strong", null, Text(p, "brand") ?? site.Name);
                Tag(sb, "span", null, Text(p, "address"));
                if (Text(p, "phone") is { } phone)
                {
                    Link(sb, phone, PhoneHref(phone));
                }

                Tag(sb, "small", null, Text(p, "copyright"));
                sb.Append("</div>");
                break;
            case SectionTypes.Canvas:
                RenderCanvas(sb, p);
                break;
        }

        sb.Append("</div></section>");
    }

    /// <summary>
    /// Canvas (Stencils): objects are positioned in % of the design size, so the artboard scales with the
    /// page width; font sizes and corners use container units for the same reason. On narrow screens the
    /// objects stack in reading order (top to bottom, then left to right), which is also the DOM order.
    /// Every value in a style attribute is a number or a validated hex color, and each type has fixed
    /// markup: no HTML or CSS from the client reaches the page.
    /// </summary>
    private static void RenderCanvas(StringBuilder sb, JsonElement props)
    {
        var canvas = CanvasContent.Read(props);
        var w = canvas.Width;
        var h = canvas.Height;
        sb.Append("<div class=\"cv\" style=\"aspect-ratio:").Append(CanvasContent.Css(w)).Append('/').Append(CanvasContent.Css(h));
        if (SafeColor(canvas.Background) is { } background)
        {
            sb.Append(";background:").Append(background);
        }

        sb.Append("\">");
        foreach (var o in canvas.Objects.OrderBy(o => o.Y).ThenBy(o => o.X))
        {
            var style = new StringBuilder(160)
                .Append("left:").Append(CanvasContent.Css(o.X / w * 100)).Append('%')
                .Append(";top:").Append(CanvasContent.Css(o.Y / h * 100)).Append('%')
                .Append(";width:").Append(CanvasContent.Css(o.Width / w * 100)).Append('%')
                .Append(";height:").Append(CanvasContent.Css(o.Height / h * 100)).Append('%')
                .Append(";z-index:").Append(Math.Clamp(o.Z, 0, 100_000))
                .Append(";--fs:").Append(CanvasContent.Css(o.FontSize / w * 100)).Append("cqw");
            if (o.Rotation != 0) style.Append(";transform:rotate(").Append(CanvasContent.Css(o.Rotation)).Append("deg)");
            if (o.Opacity < 1) style.Append(";opacity:").Append(CanvasContent.Css(Math.Clamp(o.Opacity, 0, 1)));
            if (SafeColor(o.Fill) is { } fill) style.Append(";background:").Append(fill);
            if (SafeColor(o.Color) is { } color) style.Append(";color:").Append(color);
            if (o.StrokeWidth > 0)
            {
                style.Append(";border:").Append(CanvasContent.Css(Math.Clamp(o.StrokeWidth, 0, 20))).Append("px solid ")
                     .Append(SafeColor(o.Stroke) ?? "#0f172a");
            }

            if (o.Radius > 0) style.Append(";border-radius:").Append(CanvasContent.Css(o.Radius / w * 100)).Append("cqw");
            var attrs = $" style=\"{E(style.ToString())}\"";
            var text = o.Text ?? string.Empty;
            var label = string.IsNullOrWhiteSpace(text) ? null : text;

            switch (o.Type)
            {
                case CanvasObjectTypes.Rectangle:
                    sb.Append("<div class=\"co co-rectangle\" aria-hidden=\"true\"").Append(attrs).Append("></div>");
                    break;
                case CanvasObjectTypes.Note:
                    sb.Append("<aside class=\"co co-note\"").Append(attrs).Append("><p>").Append(E(text)).Append("</p></aside>");
                    break;
                case CanvasObjectTypes.Heading:
                    sb.Append("<h2 class=\"co co-heading\"").Append(attrs).Append('>').Append(E(text)).Append("</h2>");
                    break;
                case CanvasObjectTypes.Text:
                    sb.Append("<p class=\"co co-text\"").Append(attrs).Append('>').Append(E(text)).Append("</p>");
                    break;
                case CanvasObjectTypes.Label:
                    sb.Append("<span class=\"co co-label\"").Append(attrs).Append('>').Append(E(text)).Append("</span>");
                    break;
                case CanvasObjectTypes.Link:
                case CanvasObjectTypes.Button:
                    var cssClass = o.Type == CanvasObjectTypes.Link ? "co co-link" : "co co-button";
                    if (SafeUrl(o.Href) is { } href)
                    {
                        sb.Append("<a class=\"").Append(cssClass).Append("\" href=\"").Append(E(href)).Append('"');
                        if (IsExternal(href))
                        {
                            sb.Append(" rel=\"noopener noreferrer\" target=\"_blank\"");
                        }

                        sb.Append(attrs).Append('>').Append(E(text)).Append("</a>");
                    }
                    else
                    {
                        sb.Append("<span class=\"").Append(cssClass).Append('"').Append(attrs).Append('>').Append(E(text)).Append("</span>");
                    }

                    break;
                case CanvasObjectTypes.Select:
                    sb.Append("<select class=\"co co-select\" aria-label=\"").Append(E(label ?? "Selección")).Append('"').Append(attrs).Append('>');
                    foreach (var option in o.Options.Take(CanvasContent.MaxOptions))
                    {
                        sb.Append("<option>").Append(E(option)).Append("</option>");
                    }

                    sb.Append("</select>");
                    break;
                case CanvasObjectTypes.Checkbox:
                    sb.Append("<label class=\"co co-check\"").Append(attrs).Append("><input type=\"checkbox\"")
                      .Append(o.Checked ? " checked" : string.Empty).Append("><span>").Append(E(text)).Append("</span></label>");
                    break;
                case CanvasObjectTypes.Radio:
                    var group = "r-" + o.Id.ToString("N");
                    if (o.Options.Count == 0)
                    {
                        sb.Append("<label class=\"co co-check\"").Append(attrs).Append("><input type=\"radio\" name=\"").Append(group).Append('"')
                          .Append(o.Checked ? " checked" : string.Empty).Append("><span>").Append(E(text)).Append("</span></label>");
                        break;
                    }

                    sb.Append("<fieldset class=\"co co-radio\"").Append(attrs).Append('>');
                    Tag(sb, "legend", null, label);
                    var first = true;
                    foreach (var option in o.Options.Take(CanvasContent.MaxOptions))
                    {
                        sb.Append("<label><input type=\"radio\" name=\"").Append(group).Append('"')
                          .Append(first && o.Checked ? " checked" : string.Empty).Append("><span>").Append(E(option)).Append("</span></label>");
                        first = false;
                    }

                    sb.Append("</fieldset>");
                    break;
                case CanvasObjectTypes.TextArea:
                    sb.Append("<textarea class=\"co co-textarea\" aria-label=\"").Append(E(label ?? "Texto")).Append("\" placeholder=\"")
                      .Append(E(text)).Append('"').Append(attrs).Append("></textarea>");
                    break;
                case CanvasObjectTypes.TextInput:
                    sb.Append("<input class=\"co co-input\" type=\"text\" aria-label=\"").Append(E(label ?? "Texto")).Append("\" placeholder=\"")
                      .Append(E(text)).Append('"').Append(attrs).Append('>');
                    break;
            }
        }

        sb.Append("</div>");
    }

    private static void RenderForm(StringBuilder sb, Guid websiteId, Guid pageId, PublishedSection section)
    {
        if (!SiteFormDefinition.TryParse(section.Props, out var fields))
        {
            return;
        }

        sb.Append("<form class=\"form\" method=\"post\" action=\"/api/sites/public/leads\">")
          .Append("<input type=\"hidden\" name=\"websiteId\" value=\"").Append(websiteId).Append("\">");
        if (pageId != Guid.Empty)
        {
            sb.Append("<input type=\"hidden\" name=\"pageId\" value=\"").Append(pageId).Append("\">");
        }

        sb.Append("<input type=\"hidden\" name=\"formId\" value=\"").Append(section.Id).Append("\">");

        foreach (var field in fields)
        {
            var inputType = field.Type switch
            {
                "email" => "email",
                "phone" => "tel",
                _ => "text"
            };

            sb.Append("<label>").Append(E(field.Label));
            if (field.Type == "textarea")
            {
                sb.Append("<textarea name=\"").Append(E(field.Name)).Append('"');
                if (field.IsRequired)
                {
                    sb.Append(" required");
                }

                sb.Append("></textarea>");
            }
            else
            {
                sb.Append("<input name=\"").Append(E(field.Name)).Append("\" type=\"")
                  .Append(inputType).Append('"');
                if (field.IsRequired)
                {
                    sb.Append(" required");
                }

                sb.Append('>');
            }

            sb.Append("</label>");
        }

        sb.Append("<button type=\"submit\">")
          .Append(E(Text(section.Props, "submitText") ?? "Enviar"))
          .Append("</button></form>");
    }

    private static void RenderFloatingWhatsApp(StringBuilder sb, JsonElement config)
    {
        var active = config.ValueKind == JsonValueKind.Object &&
                     config.TryGetProperty("isActive", out var a) && a.ValueKind == JsonValueKind.True;
        if (!active || WhatsAppHref(Text(config, "phoneNumber"), Text(config, "defaultMessage")) is not { } href)
        {
            return;
        }

        var position = Text(config, "position");
        var cssClasses = position switch
        {
            "bottom-left" => "wa wa-left",
            "floating" => "wa wa-floating",
            _ => "wa"
        };
        var visibilityClasses = string.Join(
            ' ',
            new[]
            {
                Boolean(config, "showOnMobile") == false ? "wa-hide-mobile" : null,
                Boolean(config, "showOnDesktop") == false ? "wa-hide-desktop" : null
            }.Where(value => value is not null));
        if (visibilityClasses.Length > 0)
        {
            cssClasses += " " + visibilityClasses;
        }

        sb.Append("<a class=\"").Append(cssClasses).Append("\" href=\"").Append(E(href)).Append("\" target=\"_blank\" rel=\"noopener noreferrer\">")
          .Append(E(Text(config, "buttonText") ?? "WhatsApp")).Append("</a>");
    }

    // ---- building blocks -------------------------------------------------------------------

    private static string E(string? value) => Html.Encode(value ?? string.Empty);

    private static string PageUrl(string host, PublishedPage page) =>
        $"https://{host}/{(page.IsHome ? string.Empty : page.Slug)}";

    /// <summary>Site-wide "do not index" (Website.SeoJson { "noIndex": true }).</summary>
    private static bool SiteNoIndex(PublishedSiteSnapshot site) =>
        site.Seo.ValueKind == JsonValueKind.Object &&
        site.Seo.TryGetProperty("noIndex", out var value) &&
        value.ValueKind == JsonValueKind.True;

    /// <summary>Social networks need absolute URLs: site paths become https://{host}/path.</summary>
    private static string? AbsoluteImageUrl(string host, string? url) =>
        SafeImageUrl(url) is { } safe
            ? safe.StartsWith('/') ? $"https://{host}{safe}" : safe
            : null;

    private static void Property(StringBuilder sb, string property, string? content)
    {
        if (!string.IsNullOrWhiteSpace(content))
        {
            sb.Append("<meta property=\"").Append(property).Append("\" content=\"").Append(E(content)).Append("\">");
        }
    }

    private static void Meta(StringBuilder sb, string name, string? content)
    {
        if (!string.IsNullOrWhiteSpace(content))
        {
            sb.Append("<meta name=\"").Append(name).Append("\" content=\"").Append(E(content)).Append("\">");
        }
    }

    private static void Tag(StringBuilder sb, string tag, string? cssClass, string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        sb.Append('<').Append(tag);
        if (cssClass is not null)
        {
            sb.Append(" class=\"").Append(cssClass).Append('"');
        }

        sb.Append('>').Append(E(text)).Append("</").Append(tag).Append('>');
    }

    private static void Paragraphs(StringBuilder sb, string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            sb.Append("<p>").Append(E(line)).Append("</p>");
        }
    }

    private static void Button(StringBuilder sb, string? text, string? href, string? color, bool primary)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        sb.Append("<a class=\"btn").Append(primary ? " primary" : string.Empty).Append("\" href=\"").Append(E(SafeUrl(href) ?? "#")).Append('"');
        if (SafeColor(color) is { } safeColor)
        {
            sb.Append(" style=\"background:").Append(safeColor).Append(";border-color:").Append(safeColor).Append('"');
        }

        if (IsExternal(href))
        {
            sb.Append(" rel=\"noopener noreferrer\" target=\"_blank\"");
        }

        sb.Append('>').Append(E(text)).Append("</a>");
    }

    private static void Link(StringBuilder sb, string text, string? href)
    {
        if (href is null)
        {
            Tag(sb, "span", null, text);
            return;
        }

        sb.Append("<a href=\"").Append(E(href)).Append("\">").Append(E(text)).Append("</a>");
    }

    private static void Li(StringBuilder sb, string? text, string? href)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        sb.Append("<li>");
        Link(sb, text, href);
        sb.Append("</li>");
    }

    private static void Figure(StringBuilder sb, string? src, string? alt, string? caption)
    {
        var safe = SafeImageUrl(src);
        if (safe is null)
        {
            return;
        }

        sb.Append("<figure><img src=\"").Append(E(safe)).Append("\" alt=\"").Append(E(alt)).Append("\" loading=\"lazy\">");
        Tag(sb, "figcaption", null, caption);
        sb.Append("</figure>");
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String &&
        !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!.Trim()
            : null;

    private static bool? Boolean(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(name, out var value) &&
        value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : null;

    private static string? Keywords(JsonElement seo)
    {
        if (seo.ValueKind != JsonValueKind.Object || !seo.TryGetProperty("keywords", out var k))
        {
            return null;
        }

        return k.ValueKind switch
        {
            JsonValueKind.String => k.GetString(),
            JsonValueKind.Array => string.Join(", ", k.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.String).Select(i => i.GetString())),
            _ => null
        };
    }

    private static IEnumerable<JsonElement> Items(JsonElement props) =>
        props.ValueKind == JsonValueKind.Object &&
        props.TryGetProperty("items", out var items) &&
        items.ValueKind == JsonValueKind.Array
            ? items.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.Object).Take(24)
            : [];

    /// <summary>http(s), mailto, tel, in-page anchors and site paths only (see <see cref="SafeUrls"/>).</summary>
    public static string? SafeUrl(string? value) => SafeUrls.Normalize(value);

    /// <summary>
    /// Images: https or a site path (<see cref="SafeUrls"/>); a Buildy public media URL (Tarea 10) is
    /// reduced to its site-relative path so it is served from the site host.
    /// </summary>
    private static string? SafeImageUrl(string? value)
    {
        if (Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var absolute) &&
            absolute.AbsolutePath.StartsWith("/api/sites/public/media/", StringComparison.OrdinalIgnoreCase) &&
            Guid.TryParse(Path.GetFileName(absolute.AbsolutePath), out var mediaId))
        {
            return $"/api/sites/public/media/{mediaId:D}";
        }

        return SafeUrls.NormalizeImage(value);
    }

    private static bool IsExternal(string? href) =>
        SafeUrl(href) is { } url && url.StartsWith("http", StringComparison.Ordinal);

    private static string? PhoneHref(string? phone)
    {
        var digits = new string((phone ?? string.Empty).Where(c => char.IsAsciiDigit(c) || c == '+').ToArray());
        return digits.Length >= 6 ? "tel:" + digits : null;
    }

    private static string? EmailHref(string? email) =>
        email is not null && EmailRegex().IsMatch(email) ? "mailto:" + email : null;

    private static string? WhatsAppHref(string? phone, string? message)
    {
        var digits = new string((phone ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        if (digits.Length < 8)
        {
            return null;
        }

        return string.IsNullOrWhiteSpace(message)
            ? $"https://wa.me/{digits}"
            : $"https://wa.me/{digits}?text={Uri.EscapeDataString(message)}";
    }

    public static string? SafeColor(string? value) =>
        value is not null && HexColor().IsMatch(value.Trim()) ? value.Trim() : null;

    private static string SectionStyle(JsonElement styles)
    {
        var parts = new List<string>(4);
        if (SafeColor(Text(styles, "backgroundColor")) is { } bg) parts.Add("background:" + bg);
        if (SafeColor(Text(styles, "textColor") ?? Text(styles, "color")) is { } fg) parts.Add("color:" + fg);
        if (Text(styles, "padding") is { } padding && Spacing().IsMatch(padding)) parts.Add("padding:" + padding);
        if (Text(styles, "textAlign") is "left" or "center" or "right" && Text(styles, "textAlign") is { } align) parts.Add("text-align:" + align);
        return string.Join(';', parts);
    }

    [GeneratedRegex(@"^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6})$")]
    private static partial Regex HexColor();

    [GeneratedRegex(@"^(?:\d{1,3}(?:\.\d{1,2})?(?:px|rem|em|%)?)(?:\s+\d{1,3}(?:\.\d{1,2})?(?:px|rem|em|%)?){0,3}$")]
    private static partial Regex Spacing();

    [GeneratedRegex(@"^[^@\s<>""]{1,64}@[^@\s<>""]{1,190}\.[a-zA-Z]{2,24}$")]
    private static partial Regex EmailRegex();

    private const string BaseCss =
        "*{box-sizing:border-box}body{margin:0;font-family:system-ui,-apple-system,'Segoe UI',Roboto,sans-serif;color:#0f172a;line-height:1.6}" +
        ".wrap{max-width:1100px;margin:0 auto;padding:0 1.25rem}.nav{border-bottom:1px solid #e2e8f0;background:#fff;position:sticky;top:0;z-index:5}" +
        ".nav .wrap{display:flex;align-items:center;justify-content:space-between;gap:1rem;min-height:64px;flex-wrap:wrap}" +
        ".brand{font-weight:700;color:{primary};text-decoration:none;font-size:1.15rem}nav a{margin-left:1rem;color:#334155;text-decoration:none}" +
        "nav a[aria-current]{color:{primary};font-weight:600}.s{padding:3.5rem 0}.s-hero{padding:5rem 0;background:#f8fafc}" +
        "h1{font-size:clamp(2rem,5vw,3rem);line-height:1.15;margin:.5rem 0 1rem}h2{font-size:1.75rem;margin:0 0 1rem}" +
        ".badge{display:inline-block;background:#e0e7ff;color:{primary};border-radius:999px;padding:.2rem .8rem;font-size:.85rem;font-weight:600}" +
        ".actions{display:flex;gap:.75rem;flex-wrap:wrap;margin-top:1.5rem}.btn{display:inline-block;padding:.75rem 1.4rem;border-radius:.6rem;" +
        "border:2px solid {primary};color:{primary};text-decoration:none;font-weight:600}.btn.primary{background:{primary};color:#fff}" +
        ".grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(240px,1fr));gap:1.25rem}.card{border:1px solid #e2e8f0;border-radius:.8rem;padding:1.25rem;margin:0}" +
        "figure{margin:0}img{max-width:100%;height:auto;border-radius:.6rem;display:block}figcaption,cite{color:#64748b;font-size:.9rem}" +
        ".highlight{font-weight:600;color:{primary}}.contact{list-style:none;padding:0}.contact li{margin:.35rem 0}" +
        ".form{display:grid;gap:.75rem;max-width:520px}.form label{display:grid;gap:.35rem}.form input,.form textarea{padding:.7rem;border:1px solid #cbd5e1;border-radius:.5rem;font:inherit}" +
        ".form button{padding:.75rem;border:0;border-radius:.5rem;background:{primary};color:#fff;font:inherit;font-weight:600;cursor:pointer}.s-footer{background:#0f172a;color:#e2e8f0;padding:2rem 0}" +
        ".s-footer a{color:#e2e8f0}.footer{display:flex;flex-wrap:wrap;gap:1rem;align-items:center;justify-content:space-between}" +
        ".wa{position:fixed;right:1.25rem;bottom:1.25rem;background:#25D366;color:#fff;padding:.8rem 1.2rem;border-radius:999px;text-decoration:none;font-weight:600;box-shadow:0 6px 20px rgba(0,0,0,.2)}" +
        ".wa.wa-left{right:auto;left:1.25rem}.wa-hide-mobile{display:none}@media(min-width:768px){.wa-hide-mobile{display:block}.wa-hide-desktop{display:none}}" +
        // Canvas (Stencils): artboard scaled to the content width; stacked in reading order on phones.
        ".cv{position:relative;width:100%;container-type:inline-size;overflow:hidden}" +
        ".co{position:absolute;box-sizing:border-box;margin:0;overflow:hidden;display:flex;align-items:center;font-size:var(--fs,1rem);line-height:1.25;white-space:pre-line;overflow-wrap:anywhere}" +
        ".co-heading{font-weight:700}.co-note{align-items:flex-start;padding:.6em;box-shadow:0 2px 6px rgba(15,23,42,.15)}.co-note p{margin:0}" +
        ".co-link{color:{primary};text-decoration:underline}.co-button{justify-content:center;font-weight:600;text-decoration:none;text-align:center}" +
        ".co-select,.co-input,.co-textarea{font:inherit;font-size:var(--fs,1rem);padding:.2em .45em;border:1px solid #94a3b8;background:#fff;color:inherit}" +
        ".co-textarea{resize:none;align-items:flex-start}.co-check{gap:.45em}.co-radio{border:0;padding:0;flex-direction:column;align-items:flex-start;justify-content:center;gap:.2em}" +
        ".co-radio legend{padding:0;font-weight:600}.co-radio label{display:flex;gap:.45em;align-items:center}" +
        "@media(max-width:640px){.cv{aspect-ratio:auto!important;display:flex;flex-direction:column;gap:.75rem;overflow:visible}" +
        ".co{position:static;width:auto!important;height:auto!important;min-height:2.5rem;transform:none!important;font-size:1rem}" +
        ".co-heading{font-size:1.4rem}.co-rectangle{display:none}}";
}
