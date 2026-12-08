using System.Text.Json;
using Buildy.Modules.Sites.Domain.Constants;
using Buildy.Modules.Sites.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Buildy.Modules.Sites.Infrastructure.Persistence;

public static class TemplateSeeder
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    public static IReadOnlyList<Template> CreateDefaultTemplates()
    {
        var now = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        return
        [
            BuildTemplate(
                new Guid("10000000-0000-0000-0000-000000000001"),
                "veterinaria-moderna",
                "Veterinaria Moderna",
                "Clínicas veterinarias, consultas, vacunas, urgencias 24h y reserva de citas.",
                "medical",
                ["veterinaria", "mascotas", "clínica"],
                "#059669",
                "Cuidamos a quien más quieres",
                "Medicina preventiva, laboratorio clínico y peluquería para perros y gatos.",
                now),
            BuildTemplate(
                new Guid("10000000-0000-0000-0000-000000000002"),
                "restaurante-sabor",
                "Restaurante Sabor",
                "Restaurantes, cafeterías y bares con carta digital, galería y reservas por WhatsApp.",
                "restaurant",
                ["restaurante", "gastronomía", "menú", "reservas"],
                "#DC2626",
                "El verdadero sabor de casa, elevado",
                "Ingredientes de temporada, brasas lentas y reservas en línea.",
                now),
            BuildTemplate(
                new Guid("10000000-0000-0000-0000-000000000003"),
                "consultorio-profesional",
                "Consultorio Profesional",
                "Ideal para médicos, psicólogos, abogados, contadores y consultores independientes.",
                "business",
                ["consultorio", "profesional", "citas", "servicios"],
                "#2563EB",
                "Acompañamiento profesional cercano y confiable",
                "Evaluación integral y seguimiento personalizado presencial u online.",
                now),
            BuildTemplate(
                new Guid("10000000-0000-0000-0000-000000000004"),
                "servicios-tecnicos",
                "Servicios Técnicos Pro",
                "Para electricistas, gasfiteros, técnicos HVAC, soporte IT y mantenimiento.",
                "services",
                ["servicios técnicos", "mantenimiento", "reparaciones"],
                "#EA580C",
                "Soluciones técnicas rápidas y garantizadas",
                "Atención a domicilio con garantía escrita en electricidad, HVAC y gasfitería.",
                now),
            BuildTemplate(
                new Guid("10000000-0000-0000-0000-000000000005"),
                "tienda-barrio",
                "Tienda de Barrio",
                "Bodegas, minimarkets, panaderías y comercios locales con pedidos por WhatsApp.",
                "retail",
                ["tienda", "bodega", "minimarket", "delivery local"],
                "#7C3AED",
                "Todo fresco, cerca de ti y al mejor precio",
                "Pan caliente, frutas frescas y abarrotes directo a tu puerta.",
                now)
        ];
    }

    public static async Task SeedAsync(SitesDbContext dbContext, CancellationToken ct = default)
    {
        var existingNames = await dbContext.Templates.Select(t => t.Name).ToListAsync(ct);
        var existingSet = existingNames.ToHashSet(StringComparer.OrdinalIgnoreCase);

        var missing = CreateDefaultTemplates().Where(t => !existingSet.Contains(t.Name)).ToList();
        if (missing.Count == 0)
        {
            return;
        }

        await dbContext.Templates.AddRangeAsync(missing, ct);
        await dbContext.SaveChangesAsync(ct);
    }

    private static Template BuildTemplate(
        Guid id,
        string name,
        string displayName,
        string description,
        string category,
        string[] tags,
        string primaryColor,
        string headline,
        string subheadline,
        DateTimeOffset now)
    {
        var colorHexNoHash = primaryColor.TrimStart('#');
        var pages = new[]
        {
            new
            {
                title = "Inicio",
                slug = "",
                isHome = true,
                description = description,
                sections = new[]
                {
                    new { type = SectionTypes.Hero, name = "Portada", propsJson = JsonSerializer.Serialize(new { headline, subheadline, ctaText = "Contáctanos", accentColor = primaryColor }, JsonOpts), stylesJson = """{"padding":"4.5rem 2rem"}""" },
                    new { type = SectionTypes.Services, name = "Servicios", propsJson = JsonSerializer.Serialize(new { title = "Nuestros Servicios" }, JsonOpts), stylesJson = """{"padding":"3.5rem 2rem"}""" },
                    new { type = SectionTypes.Form, name = "Formulario", propsJson = JsonSerializer.Serialize(new { title = "Escríbenos", submitText = "Enviar" }, JsonOpts), stylesJson = """{"padding":"3.5rem 2rem"}""" },
                    new { type = SectionTypes.Whatsapp, name = "WhatsApp", propsJson = JsonSerializer.Serialize(new { title = "Chatea directo", buttonText = "WhatsApp" }, JsonOpts), stylesJson = """{"padding":"3rem 2rem"}""" },
                    new { type = SectionTypes.Footer, name = "Pie de página", propsJson = JsonSerializer.Serialize(new { brand = displayName }, JsonOpts), stylesJson = """{"padding":"2.5rem 2rem","backgroundColor":"#0f172a"}""" }
                }
            },
            new
            {
                title = "Servicios",
                slug = "servicios",
                isHome = false,
                description = $"Servicios de {displayName}",
                sections = new[]
                {
                    new { type = SectionTypes.Text, name = "Descripción", propsJson = JsonSerializer.Serialize(new { title = "Nuestras Especialidades", body = subheadline }, JsonOpts), stylesJson = """{"padding":"3.5rem 2rem"}""" },
                    new { type = SectionTypes.Cta, name = "Llamado a la acción", propsJson = JsonSerializer.Serialize(new { title = "¿Listo para empezar?", buttonText = "Solicitar atención" }, JsonOpts), stylesJson = """{"padding":"3rem 2rem"}""" }
                }
            },
            new
            {
                title = "Contacto",
                slug = "contacto",
                isHome = false,
                description = $"Contacto de {displayName}",
                sections = new[]
                {
                    new { type = SectionTypes.Contact, name = "Ubicación", propsJson = JsonSerializer.Serialize(new { title = "Encuéntranos" }, JsonOpts), stylesJson = """{"padding":"3.5rem 2rem"}""" },
                    new { type = SectionTypes.Form, name = "Formulario", propsJson = JsonSerializer.Serialize(new { title = "Envíanos un mensaje", submitText = "Enviar" }, JsonOpts), stylesJson = """{"padding":"3.5rem 2rem"}""" }
                }
            }
        };

        return Template.Create(
            id,
            name,
            displayName,
            description,
            category,
            JsonSerializer.Serialize(tags, JsonOpts),
            $"https://placehold.co/800x500/{colorHexNoHash}/FFFFFF?text={Uri.EscapeDataString(displayName)}",
            $"https://placehold.co/400x260/{colorHexNoHash}/FFFFFF?text={Uri.EscapeDataString(displayName)}",
            JsonSerializer.Serialize(new { primary = primaryColor }, JsonOpts),
            JsonSerializer.Serialize(new { defaultTitle = displayName, defaultDescription = description }, JsonOpts),
            JsonSerializer.Serialize(pages, JsonOpts),
            now: now);
    }
}
