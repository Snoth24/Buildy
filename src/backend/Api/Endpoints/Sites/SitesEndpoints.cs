using System.Globalization;
using System.Text.Json;
using System.ComponentModel.DataAnnotations;
using Buildy.BuildingBlocks.Application.CQRS;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.Infrastructure.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Sites.Application.Contracts;
using Buildy.Modules.Sites.Application.Seo;
using Buildy.Modules.Sites.Application.UseCases.Pages;
using Buildy.Modules.Sites.Application.UseCases.Domains;
using Buildy.Modules.Sites.Application.UseCases.Websites;
using Buildy.Modules.Sites.Domain.Errors;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Buildy.Api.Endpoints.Sites;

public static class SitesEndpoints
{
    public static IEndpointRouteBuilder MapSitesEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/sites")
            .WithTags("Sites")
            .RequireAuthorization();

        group.MapGet("/templates", async Task<Ok<IReadOnlyList<TemplateDto>>> (
            [FromQuery] string? category,
            IQueryHandler<GetTemplateCatalogQuery, Result<IReadOnlyList<TemplateDto>>> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(new GetTemplateCatalogQuery(category), cancellationToken);
            return TypedResults.Ok(result.Value!);
        })
            .WithName("GetSiteTemplates")
            .WithSummary("Get the active business template catalog (Dapper)")
            .RequirePermission(Permissions.SitesRead)
            .Produces<IReadOnlyList<TemplateDto>>();

        group.MapGet("/dashboard/stats", async Task<Results<Ok<SitesDashboardStatsDto>, ProblemHttpResult>> (
            IQueryHandler<GetDashboardStatsQuery, Result<SitesDashboardStatsDto>> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(new GetDashboardStatsQuery(), cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : ToProblemResult(result.Error!);
        })
            .WithName("GetSitesDashboardStats")
            .WithSummary("Get aggregated Sites metrics for the current tenant (Dapper)")
            .RequirePermission(Permissions.SitesRead)
            .Produces<SitesDashboardStatsDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapGet("/websites", async Task<Results<Ok<PaginatedResult<WebsiteListItemDto>>, ProblemHttpResult>> (
            [FromQuery] int page,
            [FromQuery] int pageSize,
            [FromQuery] string? search,
            [FromQuery] string? status,
            IQueryHandler<GetWebsitesQuery, Result<PaginatedResult<WebsiteListItemDto>>> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(
                new GetWebsitesQuery(page <= 0 ? 1 : page, pageSize <= 0 ? 20 : pageSize, search, status),
                cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : ToProblemResult(result.Error!);
        })
            .WithName("ListWebsites")
            .WithSummary("List websites owned by the current tenant (Dapper)")
            .RequirePermission(Permissions.SitesRead)
            .Produces<PaginatedResult<WebsiteListItemDto>>();

        group.MapGet("/websites/check-slug", async Task<Results<Ok<SlugAvailabilityDto>, ProblemHttpResult>> (
            [FromQuery] string slug,
            [FromQuery] Guid? excludeId,
            IQueryHandler<CheckSlugAvailabilityQuery, Result<SlugAvailabilityDto>> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(new CheckSlugAvailabilityQuery(slug, excludeId), cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : ToProblemResult(result.Error!);
        })
            .WithName("CheckWebsiteSlug")
            .WithSummary("Check whether a subdomain slug is available within the current tenant")
            .RequirePermission(Permissions.SitesRead)
            .Produces<SlugAvailabilityDto>();

        group.MapGet("/websites/{id:guid}", async Task<Results<Ok<WebsiteDto>, ProblemHttpResult>> (
            Guid id,
            IQueryHandler<GetWebsiteByIdQuery, Result<WebsiteDto>> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(new GetWebsiteByIdQuery(id), cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : ToProblemResult(result.Error!);
        })
            .WithName("GetWebsiteById")
            .WithSummary("Get a website and its pages summary")
            .RequirePermission(Permissions.SitesRead)
            .Produces<WebsiteDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/websites", async Task<Results<Created<WebsiteDto>, ProblemHttpResult>> (
            CreateWebsiteRequest request,
            ICommandHandler<CreateWebsiteCommand, Result<WebsiteDto>> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(
                new CreateWebsiteCommand(request.Name, request.Slug, request.Description, request.TemplateId),
                cancellationToken);

            return result.IsSuccess
                ? TypedResults.Created($"/api/sites/websites/{result.Value!.Id}", result.Value!)
                : ToProblemResult(result.Error!);
        })
            .WithName("CreateWebsite")
            .WithSummary("Create a draft website from a template or from scratch")
            .RequirePermission(Permissions.SitesWrite)
            .Produces<WebsiteDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPut("/websites/{id:guid}", async Task<Results<Ok<WebsiteDto>, ProblemHttpResult>> (
            Guid id,
            UpdateWebsiteRequest request,
            ICommandHandler<UpdateWebsiteCommand, Result<WebsiteDto>> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(
                new UpdateWebsiteCommand(
                    id,
                    request.Name,
                    request.Slug,
                    request.Description,
                    request.SeoJson,
                    request.SettingsJson,
                    request.GlobalStylesJson),
                cancellationToken);

            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : ToProblemResult(result.Error!);
        })
            .WithName("UpdateWebsite")
            .WithSummary("Update website details and settings")
            .RequirePermission(Permissions.SitesWrite)
            .Produces<WebsiteDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/websites/{id:guid}/clone", async Task<Results<Created<WebsiteDto>, ProblemHttpResult>> (
            Guid id,
            CloneWebsiteRequest request,
            ICommandHandler<DuplicateWebsiteCommand, Result<WebsiteDto>> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(
                new DuplicateWebsiteCommand(id, request.Name, request.Slug),
                cancellationToken);

            return result.IsSuccess
                ? TypedResults.Created($"/api/sites/websites/{result.Value!.Id}", result.Value!)
                : ToProblemResult(result.Error!);
        })
            .WithName("DuplicateWebsite")
            .WithSummary("Duplicate an existing website including pages and sections")
            .RequirePermission(Permissions.SitesWrite)
            .Produces<WebsiteDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/from-ai-proposal", async Task<Results<Created<WebsiteDto>, ProblemHttpResult>> (
            CreateSiteFromAiProposalRequest request,
            ICommandHandler<CreateWebsiteFromAiProposalCommand, Result<WebsiteDto>> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(
                new CreateWebsiteFromAiProposalCommand(request.SiteName, request.Slug, request.Proposal),
                cancellationToken);

            return result.IsSuccess
                ? TypedResults.Created($"/api/sites/websites/{result.Value!.Id}", result.Value!)
                : ToProblemResult(result.Error!);
        })
            .WithName("CreateWebsiteFromAiProposal")
            .WithSummary("Create a draft website from a Laby AI proposal approved by the user")
            .WithDescription("Only called after the user reviewed the proposal from POST /api/ai/site-drafts. The site is created as a draft and is never published here.")
            .RequirePermission(Permissions.SitesWrite)
            .Produces<WebsiteDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapDelete("/websites/{id:guid}", async Task<Results<NoContent, ProblemHttpResult>> (
            Guid id,
            ICommandHandler<DeleteWebsiteCommand, Result> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(new DeleteWebsiteCommand(id), cancellationToken);
            return result.IsSuccess
                ? TypedResults.NoContent()
                : ToProblemResult(result.Error!);
        })
            .WithName("DeleteWebsite")
            .WithSummary("Delete a website owned by the current tenant")
            .RequirePermission(Permissions.SitesDelete)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/websites/{id:guid}/publish", async Task<Results<Ok<WebsiteDto>, ProblemHttpResult>> (
            Guid id,
            ICommandHandler<PublishWebsiteCommand, Result<WebsiteDto>> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(new PublishWebsiteCommand(id), cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : ToProblemResult(result.Error!);
        })
            .WithName("PublishWebsite")
            .WithSummary("Publish a website to its configured free subdomain")
            .RequirePermission(Permissions.SitesPublish)
            .Produces<WebsiteDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/websites/{id:guid}/unpublish", async Task<Results<Ok<WebsiteDto>, ProblemHttpResult>> (
            Guid id,
            ICommandHandler<UnpublishWebsiteCommand, Result<WebsiteDto>> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(new UnpublishWebsiteCommand(id), cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : ToProblemResult(result.Error!);
        })
            .WithName("UnpublishWebsite")
            .WithSummary("Unpublish a website back to draft/unpublished state")
            .RequirePermission(Permissions.SitesPublish)
            .Produces<WebsiteDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/websites/{id:guid}/domains/connect", async Task<Results<Ok<DomainVerificationResultDto>, ProblemHttpResult>> (
            Guid id,
            ConnectDomainRequest request,
            ICommandHandler<ConnectCustomDomainCommand, Result<DomainVerificationResultDto>> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(new ConnectCustomDomainCommand(id, request.CustomDomain), cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : ToProblemResult(result.Error!);
        })
            .WithName("ConnectCustomDomain")
            .WithSummary("Connect a custom domain; returns the TXT (ownership) and CNAME (routing) records to create")
            .RequirePermission(Permissions.DomainsManage)
            .Produces<DomainVerificationResultDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/websites/{id:guid}/domains/verify", async Task<Results<Ok<DomainVerificationResultDto>, ProblemHttpResult>> (
            Guid id,
            ICommandHandler<VerifyCustomDomainCommand, Result<DomainVerificationResultDto>> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(new VerifyCustomDomainCommand(id), cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : ToProblemResult(result.Error!);
        })
            .WithName("VerifyCustomDomain")
            .WithSummary("Check the TXT record; status becomes verified or failed (retry allowed)")
            .RequirePermission(Permissions.DomainsManage)
            .Produces<DomainVerificationResultDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/websites/{id:guid}/domains", async Task<Results<NoContent, ProblemHttpResult>> (
            Guid id,
            ICommandHandler<DisconnectCustomDomainCommand, Result> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(new DisconnectCustomDomainCommand(id), cancellationToken);
            return result.IsSuccess
                ? TypedResults.NoContent()
                : ToProblemResult(result.Error!);
        })
            .WithName("DisconnectCustomDomain")
            .WithSummary("Disconnect the custom domain; the site stays on its free subdomain")
            .RequirePermission(Permissions.DomainsManage)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/websites/{id:guid}/pages", async Task<Results<Ok<IReadOnlyList<PageDto>>, ProblemHttpResult>> (
            Guid id,
            IQueryHandler<GetWebsitePagesQuery, Result<IReadOnlyList<PageDto>>> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(new GetWebsitePagesQuery(id), cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : ToProblemResult(result.Error!);
        })
            .WithName("GetWebsitePages")
            .WithSummary("Get all pages and sections for a website")
            .RequirePermission(Permissions.SitesRead)
            .Produces<IReadOnlyList<PageDto>>();

        group.MapGet("/websites/{id:guid}/canvas-objects/usage", async Task<Results<Ok<CanvasObjectUsageDto>, ProblemHttpResult>> (
            Guid id,
            IQueryHandler<GetCanvasObjectUsageQuery, Result<CanvasObjectUsageDto>> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(new GetCanvasObjectUsageQuery(id), cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : ToProblemResult(result.Error!);
        })
            .WithName("GetCanvasObjectUsage")
            .WithSummary("Canvas objects (Stencils) saved in the website and the plan's ObjectsPerWebsite limit")
            .RequirePermission(Permissions.SitesRead)
            .Produces<CanvasObjectUsageDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/websites/{id:guid}/pages", async Task<Results<Created<PageDto>, ProblemHttpResult>> (
            Guid id,
            CreatePageRequest request,
            ICommandHandler<CreatePageCommand, Result<PageDto>> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(
                new CreatePageCommand(id, request.Title, request.Slug, request.Description, request.IsHome),
                cancellationToken);

            return result.IsSuccess
                ? TypedResults.Created($"/api/sites/pages/{result.Value!.Id}", result.Value!)
                : ToProblemResult(result.Error!);
        })
            .WithName("CreateWebsitePage")
            .WithSummary("Add a new page to a website")
            .RequirePermission(Permissions.SitesWrite)
            .Produces<PageDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapGet("/pages/{pageId:guid}", async Task<Results<Ok<PageDto>, ProblemHttpResult>> (
            Guid pageId,
            IQueryHandler<GetPageByIdQuery, Result<PageDto>> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(new GetPageByIdQuery(pageId), cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : ToProblemResult(result.Error!);
        })
            .WithName("GetPageById")
            .WithSummary("Get a single page and its sections")
            .RequirePermission(Permissions.SitesRead)
            .Produces<PageDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/pages/{pageId:guid}", async Task<Results<Ok<PageDto>, ProblemHttpResult>> (
            Guid pageId,
            UpdatePageRequest request,
            ICommandHandler<UpdatePageCommand, Result<PageDto>> handler,
            CancellationToken cancellationToken) =>
        {
            var seo = request.Seo;
            var keywords = KeywordsText(seo?.Keywords);
            if (keywords is { IsValid: false })
            {
                return TypedResults.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Sites.Validation",
                    detail: "seo.keywords must be a string or an array of strings.");
            }

            var result = await handler.Handle(
                new UpdatePageCommand(
                    pageId,
                    request.Title,
                    request.Slug,
                    request.Description,
                    seo?.Title,
                    seo?.Description,
                    keywords?.Text,
                    seo?.NoIndex,
                    seo?.OgImageUrl),
                cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : ToProblemResult(result.Error!);
        })
            .WithName("UpdatePage")
            .WithSummary("Update a page's title, URL and SEO (title, description, keywords, noindex, social image); visible on the next publish")
            .RequirePermission(Permissions.SitesWrite)
            .Produces<PageDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/websites/{id:guid}/seo/report", async Task<Results<Ok<SeoReportDto>, ProblemHttpResult>> (
            Guid id,
            IQueryHandler<GetSeoReportQuery, Result<SeoReportDto>> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(new GetSeoReportQuery(id), cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : ToProblemResult(result.Error!);
        })
            .WithName("GetSeoReport")
            .WithSummary("SEO warnings of every page (missing/long titles and descriptions, missing alt texts, duplicate URLs)")
            .RequirePermission(Permissions.SitesRead)
            .Produces<SeoReportDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/pages/{pageId:guid}/sections", async Task<Results<Ok<PageDto>, ProblemHttpResult>> (
            Guid pageId,
            IReadOnlyList<SaveSectionRequest> sections,
            [FromHeader(Name = "If-Match")] string? ifMatch,
            ICommandHandler<SavePageSectionsCommand, Result<PageDto>> handler,
            CancellationToken cancellationToken) =>
        {
            DateTimeOffset? expectedVersion = null;
            if (!string.IsNullOrWhiteSpace(ifMatch))
            {
                if (!DateTimeOffset.TryParse(
                        ifMatch.Trim().Trim('"'),
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal,
                        out var parsed))
                {
                    return TypedResults.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Sites.InvalidIfMatch",
                        detail: "If-Match must contain the page updatedAtUtc returned by the API.");
                }

                expectedVersion = parsed;
            }

            var inputs = sections
                .Select(s => new SectionInput(
                    s.Type,
                    s.Name,
                    ToJsonText(s.Props),
                    ToJsonText(s.Styles),
                    s.IsVisible ?? true,
                    s.Id))
                .ToList();

            var result = await handler.Handle(new SavePageSectionsCommand(pageId, inputs, expectedVersion), cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : ToProblemResult(result.Error!);
        })
            .WithName("SavePageSections")
            .WithSummary("Save, reorder and sanitize the sections of a page (optimistic concurrency with If-Match)")
            .RequirePermission(Permissions.SitesWrite)
            .Produces<PageDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // Published sites, served by host (anonymous). Kept here so Program.cs needs no change.
        endpoints.MapPublicSiteEndpoints();
        endpoints.MapSitesEngagementEndpoints();

        return endpoints;
    }

    internal static ProblemHttpResult ToProblemResult(Error error)
    {
        var status = error.Code switch
        {
            "Sites.WebsiteNotFound" or "Sites.PageNotFound" or "Sites.TemplateNotFound"
                or "Sites.CustomDomainNotConnected" or "Sites.MediaFileNotFound" or "Sites.LeadNotFound"
                => StatusCodes.Status404NotFound,
            "Sites.SlugAlreadyInUse" or "Sites.PageSlugAlreadyInUse" or "Sites.PageVersionConflict"
                or "Sites.CustomDomainAlreadyInUse" or "Sites.WebsiteAlreadyHasCustomDomain" => StatusCodes.Status409Conflict,
            "Sites.PlanLimitExceeded" => StatusCodes.Status403Forbidden,
            "Sites.TenantRequired" => StatusCodes.Status401Unauthorized,
            _ => StatusCodes.Status400BadRequest
        };

        return TypedResults.Problem(
            statusCode: status,
            title: error.Code,
            detail: error.Description);
    }

    private sealed record KeywordsValue(bool IsValid, string? Text);

    /// <summary>Keywords as "a, b" or ["a", "b"]; null when absent.</summary>
    private static KeywordsValue? KeywordsText(JsonElement? keywords)
    {
        if (keywords is not { } value || value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => new KeywordsValue(true, value.GetString()),
            JsonValueKind.Array when value.EnumerateArray().All(k => k.ValueKind == JsonValueKind.String) =>
                new KeywordsValue(true, string.Join(", ", value.EnumerateArray()
                    .Select(k => k.GetString()!.Trim())
                    .Where(k => k.Length > 0)
                    .Distinct(StringComparer.OrdinalIgnoreCase))),
            _ => new KeywordsValue(false, null)
        };
    }

    /// <summary>Objects are passed on as JSON text; anything else is passed as-is so validation rejects it.</summary>
    private static string? ToJsonText(JsonElement? element) =>
        element is { ValueKind: not (JsonValueKind.Undefined or JsonValueKind.Null) } value
            ? value.GetRawText()
            : null;
}

/// <summary>
/// Section sent by the builder. Extra fields of the portal SectionDto (pageId, order, components,
/// timestamps) are ignored; the order of the array is the new order.
/// </summary>
public sealed record SaveSectionRequest
{
    /// <summary>Existing section id to update in place; any other value creates a new section.</summary>
    public string? Id { get; init; }

    [Required, StringLength(40)]
    public required string Type { get; init; }

    [StringLength(120)]
    public string? Name { get; init; }

    public JsonElement? Props { get; init; }

    public JsonElement? Styles { get; init; }

    public bool? IsVisible { get; init; }
}

public sealed record CreateWebsiteRequest
{
    [Required, StringLength(150, MinimumLength = 1)]
    public required string Name { get; init; }

    [Required, StringLength(63, MinimumLength = 3)]
    public required string Slug { get; init; }

    [StringLength(500)]
    public string? Description { get; init; }

    public Guid? TemplateId { get; init; }
}

/// <summary>Page metadata and SEO; omitted fields stay unchanged (portal UpdatePageRequest).</summary>
public sealed record UpdatePageRequest
{
    [StringLength(150, MinimumLength = 1)]
    public string? Title { get; init; }

    [StringLength(63)]
    public string? Slug { get; init; }

    [StringLength(500)]
    public string? Description { get; init; }

    public UpdatePageSeoRequest? Seo { get; init; }
}

public sealed record UpdatePageSeoRequest
{
    [StringLength(120)]
    public string? Title { get; init; }

    [StringLength(320)]
    public string? Description { get; init; }

    /// <summary>A comma-separated string or an array of strings.</summary>
    public JsonElement? Keywords { get; init; }

    public bool? NoIndex { get; init; }

    /// <summary>Social preview image: https URL or a path of the site. Empty string removes it.</summary>
    [StringLength(500)]
    public string? OgImageUrl { get; init; }
}

public sealed record ConnectDomainRequest
{
    [Required, StringLength(255, MinimumLength = 4)]
    public required string CustomDomain { get; init; }
}

public sealed record UpdateWebsiteRequest
{
    [StringLength(150, MinimumLength = 1)]
    public string? Name { get; init; }

    [StringLength(63, MinimumLength = 3)]
    public string? Slug { get; init; }

    [StringLength(500)]
    public string? Description { get; init; }

    /// <summary>JSON objects, sanitized like section content (Tarea 15B).</summary>
    [StringLength(65536)]
    public string? SeoJson { get; init; }

    [StringLength(65536)]
    public string? SettingsJson { get; init; }

    [StringLength(65536)]
    public string? GlobalStylesJson { get; init; }
}

/// <summary>Body of POST /api/sites/from-ai-proposal: the reviewed proposal plus the chosen name and subdomain.</summary>
public sealed record CreateSiteFromAiProposalRequest
{
    [Required]
    public required AiProposalInput Proposal { get; init; }

    [Required, StringLength(150, MinimumLength = 1)]
    public required string SiteName { get; init; }

    [Required, StringLength(63, MinimumLength = 3)]
    public required string Slug { get; init; }
}

public sealed record CloneWebsiteRequest
{
    [Required, StringLength(150, MinimumLength = 1)]
    public required string Name { get; init; }

    [Required, StringLength(63, MinimumLength = 3)]
    public required string Slug { get; init; }
}

public sealed record CreatePageRequest
{
    [Required, StringLength(150, MinimumLength = 1)]
    public required string Title { get; init; }

    [StringLength(120)]
    public string? Slug { get; init; }

    [StringLength(500)]
    public string? Description { get; init; }

    public bool IsHome { get; init; }
}
