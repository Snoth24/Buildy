using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Buildy.Modules.Sites.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialSitesSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "sites");

            migrationBuilder.CreateTable(
                name: "Leads",
                schema: "sites",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WebsiteId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PageId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    FormId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Source = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    DataJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Leads", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MediaFiles",
                schema: "sites",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WebsiteId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    FileName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    OriginalName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    MimeType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    BlobPath = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Url = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    AltText = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    UploadedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MediaFiles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Templates",
                schema: "sites",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Category = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    TagsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PreviewImageUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ThumbnailUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    GlobalStylesJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SeoDefaultsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PagesJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    IsSystem = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    Version = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Templates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Websites",
                schema: "sites",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Slug = table.Column<string>(type: "nvarchar(63)", maxLength: 63, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    TemplateId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    PublishedUrl = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CustomDomain = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    CustomDomainStatus = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    CustomDomainVerificationToken = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    SslStatus = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    GlobalStylesJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SeoJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SettingsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    WhatsAppJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    PublishedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Websites", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Pages",
                schema: "sites",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WebsiteId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Slug = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Order = table.Column<int>(type: "int", nullable: false),
                    IsHome = table.Column<bool>(type: "bit", nullable: false),
                    IsPublished = table.Column<bool>(type: "bit", nullable: false),
                    SeoTitle = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SeoDescription = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    SeoKeywords = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    NoIndex = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    PublishedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Pages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Pages_Websites_WebsiteId",
                        column: x => x.WebsiteId,
                        principalSchema: "sites",
                        principalTable: "Websites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Sections",
                schema: "sites",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Type = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Order = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    PropsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    StylesJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    IsVisible = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Sections_Pages_PageId",
                        column: x => x.PageId,
                        principalSchema: "sites",
                        principalTable: "Pages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Components",
                schema: "sites",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SectionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Type = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Order = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    PropsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    StylesJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    IsVisible = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Components", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Components_Sections_SectionId",
                        column: x => x.SectionId,
                        principalSchema: "sites",
                        principalTable: "Sections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                schema: "sites",
                table: "Templates",
                columns: new[] { "Id", "Category", "CreatedAtUtc", "Description", "DisplayName", "GlobalStylesJson", "IsActive", "IsSystem", "Name", "PagesJson", "PreviewImageUrl", "SeoDefaultsJson", "TagsJson", "ThumbnailUrl", "UpdatedAtUtc", "Version" },
                values: new object[,]
                {
                    { new Guid("10000000-0000-0000-0000-000000000001"), "medical", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Clínicas veterinarias, consultas, vacunas, urgencias 24h y reserva de citas.", "Veterinaria Moderna", "{\"primary\":\"#059669\"}", true, true, "veterinaria-moderna", "[{\"title\":\"Inicio\",\"slug\":\"\",\"isHome\":true,\"description\":\"Cl\\u00EDnicas veterinarias, consultas, vacunas, urgencias 24h y reserva de citas.\",\"sections\":[{\"type\":\"hero\",\"name\":\"Portada\",\"propsJson\":\"{\\u0022headline\\u0022:\\u0022Cuidamos a quien m\\\\u00E1s quieres\\u0022,\\u0022subheadline\\u0022:\\u0022Medicina preventiva, laboratorio cl\\\\u00EDnico y peluquer\\\\u00EDa para perros y gatos.\\u0022,\\u0022ctaText\\u0022:\\u0022Cont\\\\u00E1ctanos\\u0022,\\u0022accentColor\\u0022:\\u0022#059669\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00224.5rem 2rem\\u0022}\"},{\"type\":\"services\",\"name\":\"Servicios\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Nuestros Servicios\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"},{\"type\":\"form\",\"name\":\"Formulario\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Escr\\\\u00EDbenos\\u0022,\\u0022submitText\\u0022:\\u0022Enviar\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"},{\"type\":\"whatsapp\",\"name\":\"WhatsApp\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Chatea directo\\u0022,\\u0022buttonText\\u0022:\\u0022WhatsApp\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223rem 2rem\\u0022}\"},{\"type\":\"footer\",\"name\":\"Pie de p\\u00E1gina\",\"propsJson\":\"{\\u0022brand\\u0022:\\u0022Veterinaria Moderna\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00222.5rem 2rem\\u0022,\\u0022backgroundColor\\u0022:\\u0022#0f172a\\u0022}\"}]},{\"title\":\"Servicios\",\"slug\":\"servicios\",\"isHome\":false,\"description\":\"Servicios de Veterinaria Moderna\",\"sections\":[{\"type\":\"text\",\"name\":\"Descripci\\u00F3n\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Nuestras Especialidades\\u0022,\\u0022body\\u0022:\\u0022Medicina preventiva, laboratorio cl\\\\u00EDnico y peluquer\\\\u00EDa para perros y gatos.\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"},{\"type\":\"cta\",\"name\":\"Llamado a la acci\\u00F3n\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022\\\\u00BFListo para empezar?\\u0022,\\u0022buttonText\\u0022:\\u0022Solicitar atenci\\\\u00F3n\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223rem 2rem\\u0022}\"}]},{\"title\":\"Contacto\",\"slug\":\"contacto\",\"isHome\":false,\"description\":\"Contacto de Veterinaria Moderna\",\"sections\":[{\"type\":\"contact\",\"name\":\"Ubicaci\\u00F3n\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Encu\\\\u00E9ntranos\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"},{\"type\":\"form\",\"name\":\"Formulario\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Env\\\\u00EDanos un mensaje\\u0022,\\u0022submitText\\u0022:\\u0022Enviar\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"}]}]", "https://placehold.co/800x500/059669/FFFFFF?text=Veterinaria%20Moderna", "{\"defaultTitle\":\"Veterinaria Moderna\",\"defaultDescription\":\"Cl\\u00EDnicas veterinarias, consultas, vacunas, urgencias 24h y reserva de citas.\"}", "[\"veterinaria\",\"mascotas\",\"cl\\u00EDnica\"]", "https://placehold.co/400x260/059669/FFFFFF?text=Veterinaria%20Moderna", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "1.0.0" },
                    { new Guid("10000000-0000-0000-0000-000000000002"), "restaurant", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Restaurantes, cafeterías y bares con carta digital, galería y reservas por WhatsApp.", "Restaurante Sabor", "{\"primary\":\"#DC2626\"}", true, true, "restaurante-sabor", "[{\"title\":\"Inicio\",\"slug\":\"\",\"isHome\":true,\"description\":\"Restaurantes, cafeter\\u00EDas y bares con carta digital, galer\\u00EDa y reservas por WhatsApp.\",\"sections\":[{\"type\":\"hero\",\"name\":\"Portada\",\"propsJson\":\"{\\u0022headline\\u0022:\\u0022El verdadero sabor de casa, elevado\\u0022,\\u0022subheadline\\u0022:\\u0022Ingredientes de temporada, brasas lentas y reservas en l\\\\u00EDnea.\\u0022,\\u0022ctaText\\u0022:\\u0022Cont\\\\u00E1ctanos\\u0022,\\u0022accentColor\\u0022:\\u0022#DC2626\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00224.5rem 2rem\\u0022}\"},{\"type\":\"services\",\"name\":\"Servicios\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Nuestros Servicios\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"},{\"type\":\"form\",\"name\":\"Formulario\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Escr\\\\u00EDbenos\\u0022,\\u0022submitText\\u0022:\\u0022Enviar\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"},{\"type\":\"whatsapp\",\"name\":\"WhatsApp\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Chatea directo\\u0022,\\u0022buttonText\\u0022:\\u0022WhatsApp\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223rem 2rem\\u0022}\"},{\"type\":\"footer\",\"name\":\"Pie de p\\u00E1gina\",\"propsJson\":\"{\\u0022brand\\u0022:\\u0022Restaurante Sabor\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00222.5rem 2rem\\u0022,\\u0022backgroundColor\\u0022:\\u0022#0f172a\\u0022}\"}]},{\"title\":\"Servicios\",\"slug\":\"servicios\",\"isHome\":false,\"description\":\"Servicios de Restaurante Sabor\",\"sections\":[{\"type\":\"text\",\"name\":\"Descripci\\u00F3n\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Nuestras Especialidades\\u0022,\\u0022body\\u0022:\\u0022Ingredientes de temporada, brasas lentas y reservas en l\\\\u00EDnea.\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"},{\"type\":\"cta\",\"name\":\"Llamado a la acci\\u00F3n\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022\\\\u00BFListo para empezar?\\u0022,\\u0022buttonText\\u0022:\\u0022Solicitar atenci\\\\u00F3n\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223rem 2rem\\u0022}\"}]},{\"title\":\"Contacto\",\"slug\":\"contacto\",\"isHome\":false,\"description\":\"Contacto de Restaurante Sabor\",\"sections\":[{\"type\":\"contact\",\"name\":\"Ubicaci\\u00F3n\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Encu\\\\u00E9ntranos\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"},{\"type\":\"form\",\"name\":\"Formulario\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Env\\\\u00EDanos un mensaje\\u0022,\\u0022submitText\\u0022:\\u0022Enviar\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"}]}]", "https://placehold.co/800x500/DC2626/FFFFFF?text=Restaurante%20Sabor", "{\"defaultTitle\":\"Restaurante Sabor\",\"defaultDescription\":\"Restaurantes, cafeter\\u00EDas y bares con carta digital, galer\\u00EDa y reservas por WhatsApp.\"}", "[\"restaurante\",\"gastronom\\u00EDa\",\"men\\u00FA\",\"reservas\"]", "https://placehold.co/400x260/DC2626/FFFFFF?text=Restaurante%20Sabor", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "1.0.0" },
                    { new Guid("10000000-0000-0000-0000-000000000003"), "business", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Ideal para médicos, psicólogos, abogados, contadores y consultores independientes.", "Consultorio Profesional", "{\"primary\":\"#2563EB\"}", true, true, "consultorio-profesional", "[{\"title\":\"Inicio\",\"slug\":\"\",\"isHome\":true,\"description\":\"Ideal para m\\u00E9dicos, psic\\u00F3logos, abogados, contadores y consultores independientes.\",\"sections\":[{\"type\":\"hero\",\"name\":\"Portada\",\"propsJson\":\"{\\u0022headline\\u0022:\\u0022Acompa\\\\u00F1amiento profesional cercano y confiable\\u0022,\\u0022subheadline\\u0022:\\u0022Evaluaci\\\\u00F3n integral y seguimiento personalizado presencial u online.\\u0022,\\u0022ctaText\\u0022:\\u0022Cont\\\\u00E1ctanos\\u0022,\\u0022accentColor\\u0022:\\u0022#2563EB\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00224.5rem 2rem\\u0022}\"},{\"type\":\"services\",\"name\":\"Servicios\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Nuestros Servicios\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"},{\"type\":\"form\",\"name\":\"Formulario\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Escr\\\\u00EDbenos\\u0022,\\u0022submitText\\u0022:\\u0022Enviar\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"},{\"type\":\"whatsapp\",\"name\":\"WhatsApp\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Chatea directo\\u0022,\\u0022buttonText\\u0022:\\u0022WhatsApp\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223rem 2rem\\u0022}\"},{\"type\":\"footer\",\"name\":\"Pie de p\\u00E1gina\",\"propsJson\":\"{\\u0022brand\\u0022:\\u0022Consultorio Profesional\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00222.5rem 2rem\\u0022,\\u0022backgroundColor\\u0022:\\u0022#0f172a\\u0022}\"}]},{\"title\":\"Servicios\",\"slug\":\"servicios\",\"isHome\":false,\"description\":\"Servicios de Consultorio Profesional\",\"sections\":[{\"type\":\"text\",\"name\":\"Descripci\\u00F3n\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Nuestras Especialidades\\u0022,\\u0022body\\u0022:\\u0022Evaluaci\\\\u00F3n integral y seguimiento personalizado presencial u online.\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"},{\"type\":\"cta\",\"name\":\"Llamado a la acci\\u00F3n\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022\\\\u00BFListo para empezar?\\u0022,\\u0022buttonText\\u0022:\\u0022Solicitar atenci\\\\u00F3n\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223rem 2rem\\u0022}\"}]},{\"title\":\"Contacto\",\"slug\":\"contacto\",\"isHome\":false,\"description\":\"Contacto de Consultorio Profesional\",\"sections\":[{\"type\":\"contact\",\"name\":\"Ubicaci\\u00F3n\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Encu\\\\u00E9ntranos\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"},{\"type\":\"form\",\"name\":\"Formulario\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Env\\\\u00EDanos un mensaje\\u0022,\\u0022submitText\\u0022:\\u0022Enviar\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"}]}]", "https://placehold.co/800x500/2563EB/FFFFFF?text=Consultorio%20Profesional", "{\"defaultTitle\":\"Consultorio Profesional\",\"defaultDescription\":\"Ideal para m\\u00E9dicos, psic\\u00F3logos, abogados, contadores y consultores independientes.\"}", "[\"consultorio\",\"profesional\",\"citas\",\"servicios\"]", "https://placehold.co/400x260/2563EB/FFFFFF?text=Consultorio%20Profesional", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "1.0.0" },
                    { new Guid("10000000-0000-0000-0000-000000000004"), "services", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Para electricistas, gasfiteros, técnicos HVAC, soporte IT y mantenimiento.", "Servicios Técnicos Pro", "{\"primary\":\"#EA580C\"}", true, true, "servicios-tecnicos", "[{\"title\":\"Inicio\",\"slug\":\"\",\"isHome\":true,\"description\":\"Para electricistas, gasfiteros, t\\u00E9cnicos HVAC, soporte IT y mantenimiento.\",\"sections\":[{\"type\":\"hero\",\"name\":\"Portada\",\"propsJson\":\"{\\u0022headline\\u0022:\\u0022Soluciones t\\\\u00E9cnicas r\\\\u00E1pidas y garantizadas\\u0022,\\u0022subheadline\\u0022:\\u0022Atenci\\\\u00F3n a domicilio con garant\\\\u00EDa escrita en electricidad, HVAC y gasfiter\\\\u00EDa.\\u0022,\\u0022ctaText\\u0022:\\u0022Cont\\\\u00E1ctanos\\u0022,\\u0022accentColor\\u0022:\\u0022#EA580C\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00224.5rem 2rem\\u0022}\"},{\"type\":\"services\",\"name\":\"Servicios\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Nuestros Servicios\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"},{\"type\":\"form\",\"name\":\"Formulario\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Escr\\\\u00EDbenos\\u0022,\\u0022submitText\\u0022:\\u0022Enviar\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"},{\"type\":\"whatsapp\",\"name\":\"WhatsApp\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Chatea directo\\u0022,\\u0022buttonText\\u0022:\\u0022WhatsApp\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223rem 2rem\\u0022}\"},{\"type\":\"footer\",\"name\":\"Pie de p\\u00E1gina\",\"propsJson\":\"{\\u0022brand\\u0022:\\u0022Servicios T\\\\u00E9cnicos Pro\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00222.5rem 2rem\\u0022,\\u0022backgroundColor\\u0022:\\u0022#0f172a\\u0022}\"}]},{\"title\":\"Servicios\",\"slug\":\"servicios\",\"isHome\":false,\"description\":\"Servicios de Servicios T\\u00E9cnicos Pro\",\"sections\":[{\"type\":\"text\",\"name\":\"Descripci\\u00F3n\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Nuestras Especialidades\\u0022,\\u0022body\\u0022:\\u0022Atenci\\\\u00F3n a domicilio con garant\\\\u00EDa escrita en electricidad, HVAC y gasfiter\\\\u00EDa.\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"},{\"type\":\"cta\",\"name\":\"Llamado a la acci\\u00F3n\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022\\\\u00BFListo para empezar?\\u0022,\\u0022buttonText\\u0022:\\u0022Solicitar atenci\\\\u00F3n\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223rem 2rem\\u0022}\"}]},{\"title\":\"Contacto\",\"slug\":\"contacto\",\"isHome\":false,\"description\":\"Contacto de Servicios T\\u00E9cnicos Pro\",\"sections\":[{\"type\":\"contact\",\"name\":\"Ubicaci\\u00F3n\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Encu\\\\u00E9ntranos\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"},{\"type\":\"form\",\"name\":\"Formulario\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Env\\\\u00EDanos un mensaje\\u0022,\\u0022submitText\\u0022:\\u0022Enviar\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"}]}]", "https://placehold.co/800x500/EA580C/FFFFFF?text=Servicios%20T%C3%A9cnicos%20Pro", "{\"defaultTitle\":\"Servicios T\\u00E9cnicos Pro\",\"defaultDescription\":\"Para electricistas, gasfiteros, t\\u00E9cnicos HVAC, soporte IT y mantenimiento.\"}", "[\"servicios t\\u00E9cnicos\",\"mantenimiento\",\"reparaciones\"]", "https://placehold.co/400x260/EA580C/FFFFFF?text=Servicios%20T%C3%A9cnicos%20Pro", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "1.0.0" },
                    { new Guid("10000000-0000-0000-0000-000000000005"), "retail", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Bodegas, minimarkets, panaderías y comercios locales con pedidos por WhatsApp.", "Tienda de Barrio", "{\"primary\":\"#7C3AED\"}", true, true, "tienda-barrio", "[{\"title\":\"Inicio\",\"slug\":\"\",\"isHome\":true,\"description\":\"Bodegas, minimarkets, panader\\u00EDas y comercios locales con pedidos por WhatsApp.\",\"sections\":[{\"type\":\"hero\",\"name\":\"Portada\",\"propsJson\":\"{\\u0022headline\\u0022:\\u0022Todo fresco, cerca de ti y al mejor precio\\u0022,\\u0022subheadline\\u0022:\\u0022Pan caliente, frutas frescas y abarrotes directo a tu puerta.\\u0022,\\u0022ctaText\\u0022:\\u0022Cont\\\\u00E1ctanos\\u0022,\\u0022accentColor\\u0022:\\u0022#7C3AED\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00224.5rem 2rem\\u0022}\"},{\"type\":\"services\",\"name\":\"Servicios\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Nuestros Servicios\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"},{\"type\":\"form\",\"name\":\"Formulario\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Escr\\\\u00EDbenos\\u0022,\\u0022submitText\\u0022:\\u0022Enviar\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"},{\"type\":\"whatsapp\",\"name\":\"WhatsApp\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Chatea directo\\u0022,\\u0022buttonText\\u0022:\\u0022WhatsApp\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223rem 2rem\\u0022}\"},{\"type\":\"footer\",\"name\":\"Pie de p\\u00E1gina\",\"propsJson\":\"{\\u0022brand\\u0022:\\u0022Tienda de Barrio\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00222.5rem 2rem\\u0022,\\u0022backgroundColor\\u0022:\\u0022#0f172a\\u0022}\"}]},{\"title\":\"Servicios\",\"slug\":\"servicios\",\"isHome\":false,\"description\":\"Servicios de Tienda de Barrio\",\"sections\":[{\"type\":\"text\",\"name\":\"Descripci\\u00F3n\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Nuestras Especialidades\\u0022,\\u0022body\\u0022:\\u0022Pan caliente, frutas frescas y abarrotes directo a tu puerta.\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"},{\"type\":\"cta\",\"name\":\"Llamado a la acci\\u00F3n\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022\\\\u00BFListo para empezar?\\u0022,\\u0022buttonText\\u0022:\\u0022Solicitar atenci\\\\u00F3n\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223rem 2rem\\u0022}\"}]},{\"title\":\"Contacto\",\"slug\":\"contacto\",\"isHome\":false,\"description\":\"Contacto de Tienda de Barrio\",\"sections\":[{\"type\":\"contact\",\"name\":\"Ubicaci\\u00F3n\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Encu\\\\u00E9ntranos\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"},{\"type\":\"form\",\"name\":\"Formulario\",\"propsJson\":\"{\\u0022title\\u0022:\\u0022Env\\\\u00EDanos un mensaje\\u0022,\\u0022submitText\\u0022:\\u0022Enviar\\u0022}\",\"stylesJson\":\"{\\u0022padding\\u0022:\\u00223.5rem 2rem\\u0022}\"}]}]", "https://placehold.co/800x500/7C3AED/FFFFFF?text=Tienda%20de%20Barrio", "{\"defaultTitle\":\"Tienda de Barrio\",\"defaultDescription\":\"Bodegas, minimarkets, panader\\u00EDas y comercios locales con pedidos por WhatsApp.\"}", "[\"tienda\",\"bodega\",\"minimarket\",\"delivery local\"]", "https://placehold.co/400x260/7C3AED/FFFFFF?text=Tienda%20de%20Barrio", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "1.0.0" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_Components_SectionId",
                schema: "sites",
                table: "Components",
                column: "SectionId");

            migrationBuilder.CreateIndex(
                name: "IX_Components_TenantId_SectionId_Order",
                schema: "sites",
                table: "Components",
                columns: new[] { "TenantId", "SectionId", "Order" });

            migrationBuilder.CreateIndex(
                name: "IX_Leads_TenantId_WebsiteId_CreatedAtUtc",
                schema: "sites",
                table: "Leads",
                columns: new[] { "TenantId", "WebsiteId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_MediaFiles_TenantId_WebsiteId",
                schema: "sites",
                table: "MediaFiles",
                columns: new[] { "TenantId", "WebsiteId" });

            migrationBuilder.CreateIndex(
                name: "IX_Pages_TenantId_WebsiteId_Slug",
                schema: "sites",
                table: "Pages",
                columns: new[] { "TenantId", "WebsiteId", "Slug" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Pages_WebsiteId_Order",
                schema: "sites",
                table: "Pages",
                columns: new[] { "WebsiteId", "Order" });

            migrationBuilder.CreateIndex(
                name: "IX_Sections_PageId",
                schema: "sites",
                table: "Sections",
                column: "PageId");

            migrationBuilder.CreateIndex(
                name: "IX_Sections_TenantId_PageId_Order",
                schema: "sites",
                table: "Sections",
                columns: new[] { "TenantId", "PageId", "Order" });

            migrationBuilder.CreateIndex(
                name: "IX_Templates_IsActive_Category",
                schema: "sites",
                table: "Templates",
                columns: new[] { "IsActive", "Category" });

            migrationBuilder.CreateIndex(
                name: "IX_Templates_Name",
                schema: "sites",
                table: "Templates",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Websites_CustomDomain",
                schema: "sites",
                table: "Websites",
                column: "CustomDomain");

            migrationBuilder.CreateIndex(
                name: "IX_Websites_Slug",
                schema: "sites",
                table: "Websites",
                column: "Slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Websites_TenantId_Status",
                schema: "sites",
                table: "Websites",
                columns: new[] { "TenantId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Components",
                schema: "sites");

            migrationBuilder.DropTable(
                name: "Leads",
                schema: "sites");

            migrationBuilder.DropTable(
                name: "MediaFiles",
                schema: "sites");

            migrationBuilder.DropTable(
                name: "Templates",
                schema: "sites");

            migrationBuilder.DropTable(
                name: "Sections",
                schema: "sites");

            migrationBuilder.DropTable(
                name: "Pages",
                schema: "sites");

            migrationBuilder.DropTable(
                name: "Websites",
                schema: "sites");
        }
    }
}
