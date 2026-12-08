using System.ComponentModel.DataAnnotations;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.Infrastructure.Security;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Buildy.Api.Endpoints.PlatformAdmin;

public static class PlatformAuditEndpoints
{
    public static IEndpointRouteBuilder MapPlatformAuditEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var audit = endpoints.MapGroup("/api/platform/audit")
            .WithTags("Platform Audit");

        audit.MapGet("", async Task<Ok<PlatformAuditPageResponse>> (
            [AsParameters] PlatformAuditQueryRequest request,
            IPlatformAuditQueryService queryService,
            IPlatformAuditLogger auditLogger,
            CancellationToken cancellationToken) =>
        {
            var result = await queryService.GetPageAsync(
                category: null,
                request.Page,
                request.PageSize,
                cancellationToken);
            await auditLogger.LogAsync(
                new PlatformAuditEvent(
                    PlatformAuditCategory.PlatformAccess,
                    PlatformPermissions.AuditRead,
                    PlatformAuditActions.AuditRead,
                    "platform-audit",
                    null,
                    null,
                    null,
                    PlatformAuditOutcome.Succeeded),
                cancellationToken);
            return TypedResults.Ok(ToResponse(result));
        })
            .WithName("GetPlatformAudit")
            .WithSummary("Read platform-wide audit events")
            .WithDescription("Available only to operators with platform.audit.read.")
            .RequirePermission(PlatformPermissions.AuditRead)
            .Produces<PlatformAuditPageResponse>()
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        audit.MapGet("/support", async Task<Ok<PlatformAuditPageResponse>> (
            [AsParameters] PlatformAuditQueryRequest request,
            IPlatformAuditQueryService queryService,
            IPlatformAuditLogger auditLogger,
            CancellationToken cancellationToken) =>
        {
            var result = await queryService.GetPageAsync(
                PlatformAuditCategory.Support,
                request.Page,
                request.PageSize,
                cancellationToken);
            await auditLogger.LogAsync(
                new PlatformAuditEvent(
                    PlatformAuditCategory.Support,
                    PlatformPermissions.AuditReadSupport,
                    PlatformAuditActions.AuditRead,
                    "platform-audit",
                    null,
                    null,
                    null,
                    PlatformAuditOutcome.Succeeded),
                cancellationToken);
            return TypedResults.Ok(ToResponse(result));
        })
            .WithName("GetPlatformSupportAudit")
            .WithSummary("Read support-related platform audit events")
            .WithDescription("Available only to operators with platform.audit.read.support or platform.audit.read.")
            .RequirePermission(PlatformPermissions.AuditReadSupport)
            .Produces<PlatformAuditPageResponse>()
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        audit.MapGet("/billing", async Task<Ok<PlatformAuditPageResponse>> (
            [AsParameters] PlatformAuditQueryRequest request,
            IPlatformAuditQueryService queryService,
            IPlatformAuditLogger auditLogger,
            CancellationToken cancellationToken) =>
        {
            var result = await queryService.GetPageAsync(
                PlatformAuditCategory.Billing,
                request.Page,
                request.PageSize,
                cancellationToken);
            await auditLogger.LogAsync(
                new PlatformAuditEvent(
                    PlatformAuditCategory.Billing,
                    PlatformPermissions.AuditReadBilling,
                    PlatformAuditActions.AuditRead,
                    "platform-audit",
                    null,
                    null,
                    null,
                    PlatformAuditOutcome.Succeeded),
                cancellationToken);
            return TypedResults.Ok(ToResponse(result));
        })
            .WithName("GetPlatformBillingAudit")
            .WithSummary("Read billing-related platform audit events")
            .WithDescription("Available only to operators with platform.audit.read.billing or platform.audit.read.")
            .RequirePermission(PlatformPermissions.AuditReadBilling)
            .Produces<PlatformAuditPageResponse>()
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        return endpoints;
    }

    private static PlatformAuditPageResponse ToResponse(PlatformAuditPage page) =>
        new(
            page.Items.Select(item => new PlatformAuditRecordResponse(
                item.Id,
                item.ActorUserId,
                item.Permission,
                item.Action,
                item.ResourceType,
                item.ResourceId,
                item.TargetTenantId,
                item.TargetUserId,
                item.Category.ToString(),
                item.Outcome.ToString(),
                item.Reason,
                item.OccurredAtUtc,
                item.CorrelationId)).ToArray(),
            page.Page,
            page.PageSize,
            page.TotalCount);
}

/// <summary>Pagination for a platform audit query.</summary>
public sealed record PlatformAuditQueryRequest
{
    /// <summary>One-based page number.</summary>
    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    /// <summary>Maximum records per page, up to 100.</summary>
    [Range(1, 100)]
    public int PageSize { get; init; } = 50;
}

/// <summary>A page of platform audit records.</summary>
public sealed record PlatformAuditPageResponse(
    IReadOnlyCollection<PlatformAuditRecordResponse> Items,
    int Page,
    int PageSize,
    long TotalCount);

/// <summary>One administrative action record without user credentials or other secrets.</summary>
public sealed record PlatformAuditRecordResponse(
    Guid Id,
    Guid ActorUserId,
    string Permission,
    string Action,
    string ResourceType,
    Guid? ResourceId,
    Guid? TargetTenantId,
    Guid? TargetUserId,
    string Category,
    string Outcome,
    string? Reason,
    DateTimeOffset OccurredAtUtc,
    string CorrelationId);
