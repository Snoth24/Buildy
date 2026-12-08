using Buildy.Modules.AI.Application.Contracts;

namespace Buildy.Modules.AI.Infrastructure.Providers;

public sealed class DeterministicFakeAiProvider : IAiProvider
{
    public Task<AiSiteDraftProposal> GenerateSiteDraftAsync(
        AiSiteDraftRequest request,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ct.ThrowIfCancellationRequested();

        var english = request.Language.StartsWith("en", StringComparison.OrdinalIgnoreCase);
        var kind = DetectBusinessType(request.BusinessDescription, english);
        var name = FindBusinessName(request.BusinessDescription) ??
                   (english ? $"Your {kind.Name}" : $"Tu {kind.Name}");
        var style = string.IsNullOrWhiteSpace(request.Tone)
            ? english ? "clear and welcoming" : "claro y cercano"
            : request.Tone.Trim();

        var proposal = english
            ? CreateEnglishProposal(name, kind, style)
            : CreateSpanishProposal(name, kind, style);

        return Task.FromResult(proposal);
    }

    private static AiSiteDraftProposal CreateSpanishProposal(
        string businessName,
        BusinessKind kind,
        string tone)
    {
        var pages = new AiPageProposal[]
        {
            new(
                "inicio",
                "Inicio",
                [
                    new(
                        SectionTypes.Hero,
                        $"Bienvenido a {businessName}",
                        $"Descubre una atención {tone}, pensada para ayudarte con {kind.Value} de confianza.",
                        new Dictionary<string, string>
                        {
                            ["buttonText"] = "Conócenos",
                            ["href"] = "#servicios"
                        }),
                    new(
                        SectionTypes.About,
                        "Un servicio en el que puedes confiar",
                        $"En {businessName} te ayudamos a encontrar la solución adecuada, con atención cercana y transparente.",
                        null),
                    new(
                        SectionTypes.Services,
                        "Cómo podemos ayudarte",
                        string.Join("; ", kind.Services),
                        new Dictionary<string, string> { ["items"] = string.Join("|", kind.Services) }),
                    new(
                        SectionTypes.Cta,
                        "Da el siguiente paso",
                        "Escríbenos y cuéntanos qué necesitas.",
                        new Dictionary<string, string>
                        {
                            ["buttonText"] = "Contactar",
                            ["href"] = "/contacto"
                        }),
                    new(
                        SectionTypes.Footer,
                        businessName,
                        "Agrega aquí tus horarios, dirección y redes sociales.",
                        null)
                ],
                new AiSeoProposal(
                    $"{businessName} | {kind.Name}",
                    $"Conoce los servicios de {businessName}. Atención cercana y soluciones pensadas para ti.",
                    [kind.Name, "servicios", "negocio local"])),
            new(
                "servicios",
                "Servicios",
                [
                    new(
                        SectionTypes.Hero,
                        $"Servicios de {businessName}",
                        $"Opciones claras y atención personalizada para tus necesidades de {kind.Value}.",
                        null),
                    new(
                        SectionTypes.Services,
                        "Nuestros servicios",
                        string.Join("; ", kind.Services),
                        new Dictionary<string, string> { ["items"] = string.Join("|", kind.Services) }),
                    new(
                        SectionTypes.Cta,
                        "¿Tienes una consulta?",
                        "Nuestro equipo puede orientarte para elegir la mejor opción.",
                        new Dictionary<string, string>
                        {
                            ["buttonText"] = "Hablemos",
                            ["href"] = "/contacto"
                        })
                ],
                new AiSeoProposal(
                    $"Servicios | {businessName}",
                    $"Explora los servicios de {businessName} y encuentra la opción adecuada para ti.",
                    [kind.Name, "servicios", "atención personalizada"])),
            new(
                "contacto",
                "Contacto",
                [
                    new(
                        SectionTypes.Contact,
                        "Estamos para ayudarte",
                        "Déjanos tus datos y nos pondremos en contacto contigo.",
                        null),
                    new(
                        SectionTypes.Form,
                        "Cuéntanos qué necesitas",
                        "Completa el formulario y responderemos a la brevedad.",
                        new Dictionary<string, string>
                        {
                            ["fields"] = "name,email,phone,message",
                            ["submitText"] = "Enviar consulta"
                        }),
                    new(
                        SectionTypes.Whatsapp,
                        "¿Prefieres WhatsApp?",
                        "Agrega el número de WhatsApp de tu negocio para recibir consultas.",
                        new Dictionary<string, string> { ["phoneNumber"] = string.Empty })
                ],
                new AiSeoProposal(
                    $"Contacto | {businessName}",
                    $"Contacta a {businessName} para consultar por nuestros servicios.",
                    ["contacto", "consulta", kind.Name]))
        };

        return new AiSiteDraftProposal(
            businessName,
            kind.Name,
            pages,
            new AiSeoProposal(
                $"{businessName} | {kind.Name}",
                $"Conoce {businessName}: servicios de {kind.Value} con atención cercana y personalizada.",
                [kind.Name, "servicios", "negocio local"]),
            new AiPaletteProposal(
                kind.Primary,
                kind.Secondary,
                kind.Accent,
                "#FFFFFF",
                "#1F2937"),
            "Borrador inicial: revisa los textos, agrega datos reales y confirma los enlaces antes de guardar o publicar.");
    }

    private static AiSiteDraftProposal CreateEnglishProposal(
        string businessName,
        BusinessKind kind,
        string tone)
    {
        var pages = new AiPageProposal[]
        {
            new(
                "home",
                "Home",
                [
                    new(
                        SectionTypes.Hero,
                        $"Welcome to {businessName}",
                        $"Discover {tone} {kind.Value}, designed around what you need.",
                        new Dictionary<string, string>
                        {
                            ["buttonText"] = "Explore our services",
                            ["href"] = "#services"
                        }),
                    new(
                        SectionTypes.About,
                        "Service you can trust",
                        $"At {businessName}, we help you find the right solution with friendly, transparent support.",
                        null),
                    new(
                        SectionTypes.Services,
                        "How we can help",
                        string.Join("; ", kind.Services),
                        new Dictionary<string, string> { ["items"] = string.Join("|", kind.Services) }),
                    new(
                        SectionTypes.Cta,
                        "Take the next step",
                        "Tell us what you need and our team will be happy to help.",
                        new Dictionary<string, string>
                        {
                            ["buttonText"] = "Contact us",
                            ["href"] = "/contact"
                        }),
                    new(
                        SectionTypes.Footer,
                        businessName,
                        "Add your opening hours, address and social links here.",
                        null)
                ],
                new AiSeoProposal(
                    $"{businessName} | {kind.Name}",
                    $"Explore {businessName}'s services and find the right option for you.",
                    [kind.Name, "services", "local business"])),
            new(
                "services",
                "Services",
                [
                    new(
                        SectionTypes.Hero,
                        $"{businessName} services",
                        $"Clear options and personal support for your {kind.Value} needs.",
                        null),
                    new(
                        SectionTypes.Services,
                        "Our services",
                        string.Join("; ", kind.Services),
                        new Dictionary<string, string> { ["items"] = string.Join("|", kind.Services) }),
                    new(
                        SectionTypes.Cta,
                        "Have a question?",
                        "Our team can help you choose the right option.",
                        new Dictionary<string, string>
                        {
                            ["buttonText"] = "Get in touch",
                            ["href"] = "/contact"
                        })
                ],
                new AiSeoProposal(
                    $"Services | {businessName}",
                    $"Explore the services offered by {businessName}.",
                    [kind.Name, "services", "personal support"])),
            new(
                "contact",
                "Contact",
                [
                    new(
                        SectionTypes.Contact,
                        "We're here to help",
                        "Leave your details and our team will get back to you.",
                        null),
                    new(
                        SectionTypes.Form,
                        "Tell us what you need",
                        "Complete the form and we'll respond as soon as possible.",
                        new Dictionary<string, string>
                        {
                            ["fields"] = "name,email,phone,message",
                            ["submitText"] = "Send inquiry"
                        })
                ],
                new AiSeoProposal(
                    $"Contact | {businessName}",
                    $"Contact {businessName} to learn more about our services.",
                    ["contact", "inquiry", kind.Name]))
        };

        return new AiSiteDraftProposal(
            businessName,
            kind.Name,
            pages,
            new AiSeoProposal(
                $"{businessName} | {kind.Name}",
                $"Discover {businessName}: {kind.Value} with friendly, personalized service.",
                [kind.Name, "services", "local business"]),
            new AiPaletteProposal(
                kind.Primary,
                kind.Secondary,
                kind.Accent,
                "#FFFFFF",
                "#1F2937"),
            "Starter draft: review the copy, add accurate business details and confirm links before saving or publishing.");
    }

    private static BusinessKind DetectBusinessType(string description, bool english)
    {
        var normalized = description.ToLowerInvariant();
        if (ContainsAny(normalized, "veterin", "mascota", "pet", "animal"))
        {
            return english
                ? new BusinessKind("Veterinary care", "veterinary care", ["Health checkups", "Preventive care", "Personalized guidance"], "#0F766E", "#CCFBF1", "#F59E0B")
                : new BusinessKind("Veterinaria", "cuidado de mascotas", ["Consultas y controles", "Prevención y bienestar", "Orientación personalizada"], "#0F766E", "#CCFBF1", "#F59E0B");
        }

        if (ContainsAny(normalized, "restaurant", "restaurante", "cafeter", "cafe", "café", "panader", "bakery"))
        {
            return english
                ? new BusinessKind("Restaurant", "food and dining", ["Fresh daily options", "Dine-in and takeaway", "Seasonal favorites"], "#9A3412", "#FFEDD5", "#15803D")
                : new BusinessKind("Restaurante", "gastronomía", ["Opciones frescas cada día", "Atención en local y para llevar", "Especialidades de temporada"], "#9A3412", "#FFEDD5", "#15803D");
        }

        if (ContainsAny(normalized, "consultorio", "dentist", "dentista", "clinica", "clínica", "psycholog", "psicolog", "doctor", "médic", "medic"))
        {
            return english
                ? new BusinessKind("Health professional", "professional healthcare", ["Initial consultation", "Personalized care", "Follow-up appointments"], "#1D4ED8", "#DBEAFE", "#0F766E")
                : new BusinessKind("Profesional de salud", "atención profesional de salud", ["Consulta inicial", "Atención personalizada", "Seguimiento y orientación"], "#1D4ED8", "#DBEAFE", "#0F766E");
        }

        if (ContainsAny(normalized, "tecnic", "repair", "reparac", "electric", "plomer", "mantenim"))
        {
            return english
                ? new BusinessKind("Technical services", "technical services", ["Diagnostics and assessment", "Repairs and installation", "Preventive maintenance"], "#1E3A8A", "#DBEAFE", "#EA580C")
                : new BusinessKind("Servicios técnicos", "servicios técnicos", ["Diagnóstico y evaluación", "Reparación e instalación", "Mantenimiento preventivo"], "#1E3A8A", "#DBEAFE", "#EA580C");
        }

        return english
            ? new BusinessKind("Local business", "professional services", ["Personalized guidance", "Solutions tailored to your needs", "Friendly ongoing support"], "#4338CA", "#E0E7FF", "#0F766E")
            : new BusinessKind("Negocio local", "servicios profesionales", ["Orientación personalizada", "Soluciones para tus necesidades", "Atención cercana y continua"], "#4338CA", "#E0E7FF", "#0F766E");
    }

    private static string? FindBusinessName(string description)
    {
        string[] markers = ["se llama", "nombre es", "nombre:"];
        foreach (var marker in markers)
        {
            var markerIndex = description.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (markerIndex < 0)
            {
                continue;
            }

            var start = markerIndex + marker.Length;
            var candidate = description[start..]
                .TrimStart(' ', ':', '=', '\'', '"')
                .Split(['.', ',', ';', '\r', '\n'], 2)[0]
                .Trim()
                .Trim('\'', '"');
            if (candidate.Length is > 1 and <= 100)
            {
                return candidate;
            }
        }

        return null;
    }

    private static bool ContainsAny(string value, params string[] terms) =>
        terms.Any(term => value.Contains(term, StringComparison.Ordinal));

    private sealed record BusinessKind(
        string Name,
        string Value,
        IReadOnlyList<string> Services,
        string Primary,
        string Secondary,
        string Accent);
}
