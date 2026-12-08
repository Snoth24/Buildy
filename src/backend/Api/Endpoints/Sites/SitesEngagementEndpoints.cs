using System.Text.Json;
using Buildy.BuildingBlocks.Application.CQRS;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.Infrastructure.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Sites.Application.Abstractions;
using Buildy.Modules.Sites.Application.Contracts;
using Buildy.Modules.Sites.Application.Options;
using Buildy.Modules.Sites.Application.UseCases.Engagement;
using Buildy.Modules.Sites.Application.UseCases.PublicSite;
using Buildy.Modules.Sites.Domain.Errors;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Buildy.Api.Endpoints.Sites;

public static class SitesEngagementEndpoints
{
    public static IEndpointRouteBuilder MapSitesEngagementEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/sites")
            .WithTags("Sites")
            .RequireAuthorization();

        group.MapGet("/media", async Task<Results<Ok<PaginatedResult<MediaFileDto>>, ProblemHttpResult>> (
            [FromQuery] Guid? websiteId,
            [FromQuery] int page,
            [FromQuery] int pageSize,
            IQueryHandler<GetMediaFilesQuery, Result<PaginatedResult<MediaFileDto>>> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(
                new GetMediaFilesQuery(websiteId, page <= 0 ? 1 : page, pageSize <= 0 ? 20 : pageSize),
                cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : SitesEndpoints.ToProblemResult(result.Error!);
        })
            .WithName("ListSiteMedia")
            .WithSummary("List media files owned by the current tenant")
            .RequirePermission(Permissions.MediaManage)
            .Produces<PaginatedResult<MediaFileDto>>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/media", UploadMediaAsync)
            .WithName("UploadSiteMedia")
            .WithSummary("Upload a validated image into tenant-isolated Blob Storage")
            .RequirePermission(Permissions.MediaManage)
            .Accepts<IFormFile>("multipart/form-data")
            .Produces<MediaFileDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/media/{id:guid}", async Task<Results<NoContent, ProblemHttpResult>> (
            Guid id,
            ICommandHandler<DeleteMediaFileCommand, Result> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(new DeleteMediaFileCommand(id), cancellationToken);
            return result.IsSuccess
                ? TypedResults.NoContent()
                : SitesEndpoints.ToProblemResult(result.Error!);
        })
            .WithName("DeleteSiteMedia")
            .WithSummary("Delete media belonging to the current tenant")
            .RequirePermission(Permissions.MediaManage)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/media/{id:guid}/content", async Task<Results<FileStreamHttpResult, NotFound>> (
            Guid id,
            [FromServices] ISitesRepository repository,
            [FromServices] ISitesBlobStorage blobStorage,
            HttpResponse response,
            CancellationToken cancellationToken) =>
        {
            var media = await repository.GetMediaFileAsync(id, cancellationToken);
            if (media is null)
            {
                return TypedResults.NotFound();
            }

            var stream = await blobStorage.OpenReadAsync(media.BlobPath, cancellationToken);
            response.Headers.CacheControl = "private, no-store";
            return TypedResults.Stream(stream, media.MimeType);
        })
            .WithName("ReadSiteMedia")
            .WithSummary("Read media owned by the current tenant")
            .RequirePermission(Permissions.MediaManage)
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound);

        group.MapGet("/forms", async Task<Results<Ok<IReadOnlyList<FormDto>>, ProblemHttpResult>> (
            [FromQuery] Guid websiteId,
            IQueryHandler<GetWebsiteFormsQuery, Result<IReadOnlyList<FormDto>>> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(new GetWebsiteFormsQuery(websiteId), cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : SitesEndpoints.ToProblemResult(result.Error!);
        })
            .WithName("ListSiteForms")
            .WithSummary("List form sections and submission counts for a tenant website")
            .RequirePermission(Permissions.SitesRead)
            .Produces<IReadOnlyList<FormDto>>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/leads", async Task<Results<Ok<PaginatedResult<LeadDto>>, ProblemHttpResult>> (
            [FromQuery] Guid? websiteId,
            [FromQuery] int page,
            [FromQuery] int pageSize,
            IQueryHandler<GetLeadsQuery, Result<PaginatedResult<LeadDto>>> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(
                new GetLeadsQuery(websiteId, page <= 0 ? 1 : page, pageSize <= 0 ? 20 : pageSize),
                cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : SitesEndpoints.ToProblemResult(result.Error!);
        })
            .WithName("ListSiteLeads")
            .WithSummary("List captured leads owned by the current tenant")
            .RequirePermission(Permissions.LeadsRead)
            .Produces<PaginatedResult<LeadDto>>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/leads/{id:guid}", async Task<Results<Ok<LeadDto>, ProblemHttpResult>> (
            Guid id,
            IQueryHandler<GetLeadByIdQuery, Result<LeadDto>> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(new GetLeadByIdQuery(id), cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : SitesEndpoints.ToProblemResult(result.Error!);
        })
            .WithName("GetSiteLead")
            .WithSummary("Get a captured lead owned by the current tenant")
            .RequirePermission(Permissions.LeadsRead)
            .Produces<LeadDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/public/leads", SubmitPublicLeadAsync)
            .WithName("CapturePublicSiteLead")
            .WithSummary("Capture a lead from a form in a published website")
            .WithDescription("Accepts JSON API requests or standard browser form submissions. Only forms in the published snapshot can create leads.")
            .AllowAnonymous()
            .RequireRateLimiting("sites-public-leads")
            .Produces<LeadDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status200OK, contentType: "text/html");

        group.MapGet("/websites/{id:guid}/whatsapp", async Task<Results<Ok<WhatsAppConfigDto>, ProblemHttpResult>> (
            Guid id,
            IQueryHandler<GetWhatsAppConfigQuery, Result<WhatsAppConfigDto>> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(new GetWhatsAppConfigQuery(id), cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : SitesEndpoints.ToProblemResult(result.Error!);
        })
            .WithName("GetWebsiteWhatsAppConfig")
            .WithSummary("Get WhatsApp button configuration for a tenant website")
            .RequirePermission(Permissions.SitesRead)
            .Produces<WhatsAppConfigDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/websites/{id:guid}/whatsapp", async Task<Results<Ok<WhatsAppConfigDto>, ProblemHttpResult>> (
            Guid id,
            UpdateWhatsAppConfigRequest request,
            ICommandHandler<UpdateWhatsAppConfigCommand, Result<WhatsAppConfigDto>> handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(new UpdateWhatsAppConfigCommand(id, request), cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : SitesEndpoints.ToProblemResult(result.Error!);
        })
            .WithName("UpdateWebsiteWhatsAppConfig")
            .WithSummary("Validate and update WhatsApp button configuration")
            .RequirePermission(Permissions.SitesWrite)
            .Produces<WhatsAppConfigDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        endpoints.MapGet("/api/sites/public/media/{id:guid}", async Task<Results<FileStreamHttpResult, NotFound>> (
            Guid id,
            [FromServices] IQueryHandler<GetPublicMediaQuery, PublicMediaResult?> handler,
            [FromServices] ISitesBlobStorage blobStorage,
            [FromServices] SitesOptions options,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            // Fix B2-1: on a site's host, only that site's tenant's files are served.
            var media = await handler.Handle(new GetPublicMediaQuery(context.Request.Host.Value, id), cancellationToken);
            if (media is null)
            {
                context.Response.Headers.CacheControl = "no-store";
                return TypedResults.NotFound();
            }

            var stream = await blobStorage.OpenReadAsync(media.BlobPath, cancellationToken);
            // Same freshness as the pages that show it (docs/caching.md, "Regla del edge").
            context.Response.Headers.CacheControl = $"public, max-age={Math.Clamp(options.PublicCacheSeconds, 0, 3600)}";
            context.Response.Headers.Vary = "Host";
            return TypedResults.Stream(stream, media.MimeType);
        })
            .WithTags("Sites")
            .WithName("ReadPublicSiteMedia")
            .WithSummary("Serve an image attached to a tenant website")
            .AllowAnonymous()
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound);

        return endpoints;
    }

    private static async Task<Results<Created<MediaFileDto>, ProblemHttpResult>> UploadMediaAsync(
        HttpRequest request,
        ICommandHandler<UploadMediaFileCommand, Result<MediaFileDto>> handler,
        SitesOptions options,
        CancellationToken cancellationToken)
    {
        var maxRequestBytes = checked(options.MaxMediaFileSizeBytes + 64 * 1024);
        var bodySizeFeature = request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (bodySizeFeature is { IsReadOnly: false })
        {
            bodySizeFeature.MaxRequestBodySize = maxRequestBytes;
        }

        if (request.ContentLength is long requestLength && requestLength > maxRequestBytes)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status413PayloadTooLarge,
                title: "Sites.MediaUploadTooLarge",
                detail: "The multipart request exceeds the configured image size limit.");
        }

        if (!request.HasFormContentType)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Sites.InvalidMediaUpload",
                detail: "Upload an image using multipart/form-data.");
        }

        var form = await request.ReadFormAsync(cancellationToken);
        var file = form.Files.GetFile("file");
        if (file is null || file.Length <= 0 || file.Length > options.MaxMediaFileSizeBytes)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Sites.InvalidMediaUpload",
                detail: "A non-empty image within the configured size limit is required.");
        }

        Guid? websiteId = null;
        if (!string.IsNullOrWhiteSpace(form["websiteId"]))
        {
            if (!Guid.TryParse(form["websiteId"], out var parsedWebsiteId) || parsedWebsiteId == Guid.Empty)
            {
                return TypedResults.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Sites.InvalidMediaUpload",
                    detail: "The websiteId form field must be a non-empty GUID.");
            }

            websiteId = parsedWebsiteId;
        }

        await using var input = file.OpenReadStream();
        using var buffer = new MemoryStream((int)file.Length);
        await input.CopyToAsync(buffer, cancellationToken);
        var publicOrigin = $"{request.Scheme}://{request.Host.Value}";
        var result = await handler.Handle(
            new UploadMediaFileCommand(
                websiteId,
                file.FileName,
                file.ContentType,
                string.IsNullOrWhiteSpace(form["alt"]) ? null : form["alt"].ToString(),
                publicOrigin,
                buffer.ToArray()),
            cancellationToken);
        return result.IsSuccess
            ? TypedResults.Created(result.Value!.Url, result.Value!)
            : SitesEndpoints.ToProblemResult(result.Error!);
    }

    private static async Task<Results<Created<LeadDto>, ProblemHttpResult, ContentHttpResult>> SubmitPublicLeadAsync(
        HttpRequest request,
        ICommandHandler<CapturePublicLeadCommand, Result<LeadDto>> handler,
        CancellationToken cancellationToken)
    {
        CapturePublicLeadCommand command;
        if (request.HasFormContentType)
        {
            var form = await request.ReadFormAsync(cancellationToken);
            if (!Guid.TryParse(form["websiteId"], out var websiteId) ||
                !Guid.TryParse(form["formId"], out var formId) ||
                websiteId == Guid.Empty ||
                formId == Guid.Empty)
            {
                return TypedResults.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Sites.InvalidLeadSubmission",
                    detail: "A valid websiteId and formId are required.");
            }

            Guid? pageId = null;
            if (!string.IsNullOrWhiteSpace(form["pageId"]))
            {
                if (!Guid.TryParse(form["pageId"], out var parsedPageId) || parsedPageId == Guid.Empty)
                {
                    return TypedResults.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Sites.InvalidLeadSubmission",
                        detail: "The pageId form field must be a non-empty GUID.");
                }

                pageId = parsedPageId;
            }

            var data = form
                .Where(field => field.Key is not ("websiteId" or "pageId" or "formId"))
                .ToDictionary(
                    field => field.Key,
                    field => JsonSerializer.SerializeToElement(field.Value.ToString()),
                    StringComparer.Ordinal);
            command = new CapturePublicLeadCommand(websiteId, pageId, formId, data);
        }
        else
        {
            if (request.ContentType?.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) != true)
            {
                return TypedResults.Problem(
                    statusCode: StatusCodes.Status415UnsupportedMediaType,
                    title: "Sites.UnsupportedLeadContentType",
                    detail: "Submit JSON or a browser form.");
            }

            CreateLeadRequest? input;
            try
            {
                input = await request.ReadFromJsonAsync<CreateLeadRequest>(cancellationToken);
            }
            catch (JsonException)
            {
                return TypedResults.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Sites.InvalidLeadSubmission",
                    detail: "The lead submission must contain valid JSON.");
            }

            if (input is null)
            {
                return TypedResults.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Sites.InvalidLeadSubmission",
                    detail: "A lead submission is required.");
            }

            command = new CapturePublicLeadCommand(input.WebsiteId, input.PageId, input.FormId, input.Data);
        }

        var result = await handler.Handle(command, cancellationToken);
        if (result.IsFailure)
        {
            return SitesEndpoints.ToProblemResult(result.Error!);
        }

        return request.HasFormContentType
            ? TypedResults.Content(
                "<!DOCTYPE html><html lang=\"es\"><meta charset=\"utf-8\"><title>Mensaje recibido</title>" +
                "<body><main><h1>Gracias</h1><p>Recibimos tu mensaje.</p></main></body></html>",
                "text/html; charset=utf-8")
            : TypedResults.Created($"/api/sites/leads/{result.Value!.Id}", result.Value!);
    }
}
