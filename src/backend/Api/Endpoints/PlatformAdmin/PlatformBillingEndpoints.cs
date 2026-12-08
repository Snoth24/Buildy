using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.Infrastructure.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Billing.Application.Contracts;
using Buildy.Modules.Billing.Application.Contracts.Admin;
using Buildy.Modules.Billing.Domain.Payments;
using Buildy.Modules.Billing.Domain.Subscriptions;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Buildy.Api.Endpoints.PlatformAdmin;

/// <summary>
/// Platform permissions of the billing administration endpoints, as approved in SA-01
/// (docs/security/platform-admin.md). Same values as Agent A's
/// <c>BuildingBlocks.Domain.Security.PlatformPermissions</c>; switch to those constants once
/// SA-02 is in dev. No tenant role (Owner/Admin/Editor/Viewer) grants them: without the SA-02
/// platform login and grant every call is refused (403).
/// </summary>
public static class PlatformBillingPermissions
{
    /// <summary>Read subscriptions, plans, limits and manual payment requests of any tenant.</summary>
    public const string Read = "platform.billing.read";

    /// <summary>Request plan changes and schedule cancellations through the Billing service.</summary>
    public const string SubscriptionsWrite = "platform.billing.subscriptions.write";

    /// <summary>Confirm or reject manual payments through the Billing service.</summary>
    public const string PaymentsConfirm = "platform.billing.payments.confirm";
}

/// <summary>Registers the platform billing administration routes (/api/platform-admin/billing).</summary>
public static class PlatformBillingEndpoints
{
    public static IEndpointRouteBuilder MapPlatformBillingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/platform-admin/billing").WithTags("Platform admin - Billing");

        group.MapGet("/subscriptions", async Task<Ok<BillingAdminPage<BillingSubscriptionRow>>> (
            [AsParameters] SubscriptionSearch search,
            IBillingAdminService service,
            CancellationToken cancellationToken) =>
        {
            var page = await service.SearchSubscriptionsAsync(
                new BillingSubscriptionQuery(
                    search.TenantId,
                    search.PlanCode,
                    search.Status,
                    search.HasPendingPayment,
                    search.Page ?? 1,
                    search.PageSize ?? 25),
                cancellationToken);
            return TypedResults.Ok(page);
        })
            .WithName("PlatformSearchSubscriptions")
            .WithSummary("Search subscriptions of every tenant")
            .WithDescription("Paged (max 100). Filters: tenantId, planCode, status, hasPendingPayment.")
            .RequirePermission(PlatformBillingPermissions.Read);

        group.MapGet("/payments", async Task<Ok<BillingAdminPage<BillingPaymentRow>>> (
            [AsParameters] PaymentSearch search,
            IBillingAdminService service,
            CancellationToken cancellationToken) =>
        {
            var page = await service.SearchPaymentsAsync(
                new BillingPaymentQuery(search.Status, search.TenantId, search.Reference, search.Page ?? 1, search.PageSize ?? 25),
                cancellationToken);
            return TypedResults.Ok(page);
        })
            .WithName("PlatformSearchPayments")
            .WithSummary("Search manual payment requests")
            .WithDescription("Paged (max 100). Status is the stored state: Pending, Confirmed or Cancelled; isExpired marks a pending request past its due date.")
            .RequirePermission(PlatformBillingPermissions.Read);

        group.MapGet("/tenants/{tenantId:guid}", async Task<Ok<BillingTenantDetail>> (
            Guid tenantId,
            IBillingAdminService service,
            CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.GetTenantAsync(tenantId, cancellationToken)))
            .WithName("PlatformGetTenantBilling")
            .WithSummary("Billing of one tenant")
            .WithDescription("Subscription (null: implicit Free), effective plan limits and the 20 most recent payment requests.")
            .RequirePermission(PlatformBillingPermissions.Read);

        group.MapPost("/tenants/{tenantId:guid}/payments/{reference}/confirm", async Task<IResult> (
            Guid tenantId,
            string reference,
            AdminReasonRequest request,
            IBillingAdminService service,
            ICurrentUser user,
            HttpContext http,
            CancellationToken cancellationToken) =>
            ToResult(await service.ConfirmPaymentAsync(
                tenantId, reference, Actor(user, http, PlatformBillingPermissions.PaymentsConfirm, request.Reason), cancellationToken)))
            .WithName("PlatformConfirmPayment")
            .WithSummary("Confirm a manual payment")
            .WithDescription("Applies the paid plan change or renewal. Idempotent: repeating it returns changed = false. Requires a reason; audited.")
            .RequirePermission(PlatformBillingPermissions.PaymentsConfirm)
            .Produces<BillingPaymentActionResult>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/tenants/{tenantId:guid}/payments/{reference}/reject", async Task<IResult> (
            Guid tenantId,
            string reference,
            AdminReasonRequest request,
            IBillingAdminService service,
            ICurrentUser user,
            HttpContext http,
            CancellationToken cancellationToken) =>
            ToResult(await service.RejectPaymentAsync(
                tenantId, reference, Actor(user, http, PlatformBillingPermissions.PaymentsConfirm, request.Reason), cancellationToken)))
            .WithName("PlatformRejectPayment")
            .WithSummary("Reject a manual payment")
            .WithDescription("Cancels the pending request and its pending change; the current plan stays. Idempotent. Requires a reason; audited.")
            .RequirePermission(PlatformBillingPermissions.PaymentsConfirm)
            .Produces<BillingPaymentActionResult>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/tenants/{tenantId:guid}/plan-change", async Task<IResult> (
            Guid tenantId,
            AdminPlanChangeRequest request,
            IBillingAdminService service,
            ICurrentUser user,
            HttpContext http,
            CancellationToken cancellationToken) =>
            ToResult(await service.ChangePlanAsync(
                tenantId, request.PlanCode, Actor(user, http, PlatformBillingPermissions.SubscriptionsWrite, request.Reason), cancellationToken)))
            .WithName("PlatformRequestPlanChange")
            .WithSummary("Request a plan change for a tenant")
            .WithDescription("Same rules as the tenant: a paid plan creates a pending manual payment and grants nothing until it is confirmed; Free applies at once. Requires a reason; audited.")
            .RequirePermission(PlatformBillingPermissions.SubscriptionsWrite)
            .Produces<BillingChangeResult>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/tenants/{tenantId:guid}/cancel-at-period-end", async Task<IResult> (
            Guid tenantId,
            AdminReasonRequest request,
            IBillingAdminService service,
            ICurrentUser user,
            HttpContext http,
            CancellationToken cancellationToken) =>
            ToResult(await service.CancelAtPeriodEndAsync(
                tenantId, Actor(user, http, PlatformBillingPermissions.SubscriptionsWrite, request.Reason), cancellationToken)))
            .WithName("PlatformCancelSubscription")
            .WithSummary("Schedule a tenant's cancellation at period end")
            .WithDescription("The paid plan stays until the period ends; a pending payment is cancelled. Requires a reason; audited.")
            .RequirePermission(PlatformBillingPermissions.SubscriptionsWrite)
            .Produces<BillingSubscriptionSummary>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return endpoints;
    }

    private static BillingAdminActor Actor(ICurrentUser user, HttpContext http, string permission, string? reason) =>
        new(user.UserId, permission, reason ?? string.Empty, Activity.Current?.TraceId.ToString() ?? http.TraceIdentifier);

    private static IResult ToResult<T>(Result<T> result) =>
        result.IsSuccess ? TypedResults.Ok(result.Value) : Problem(result.Error!);

    public static int StatusFor(Error error) => error.Code switch
    {
        "billing.admin.reason_required" => StatusCodes.Status400BadRequest,
        "billing.plan_not_found" or "billing.payment_not_found" or "billing.admin.subscription_not_found" => StatusCodes.Status404NotFound,
        "billing.payment_already_pending" or "billing.payment_not_pending" or "billing.subscription_not_renewable" or
            "billing.admin.payment_cancelled" or "billing.admin.payment_already_confirmed" => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status400BadRequest
    };

    private static IResult Problem(Error error)
    {
        var status = StatusFor(error);
        return TypedResults.Problem(title: error.Code, detail: error.Description, statusCode: status);
    }

    /// <summary>Query string of GET /subscriptions.</summary>
    public sealed record SubscriptionSearch(
        Guid? TenantId,
        [property: MaxLength(32)] string? PlanCode,
        SubscriptionStatus? Status,
        bool? HasPendingPayment,
        int? Page,
        int? PageSize);

    /// <summary>Query string of GET /payments.</summary>
    public sealed record PaymentSearch(
        PaymentStatus? Status,
        Guid? TenantId,
        [property: MaxLength(80)] string? Reference,
        int? Page,
        int? PageSize);
}

/// <summary>Body of the platform actions that only need a reason.</summary>
public sealed record AdminReasonRequest
{
    /// <summary>Why the operator performs the action (5-500 characters); stored in the audit trail.</summary>
    [Required, MinLength(BillingAdminActor.MinReasonLength), MaxLength(BillingAdminActor.MaxReasonLength)]
    public required string Reason { get; init; }
}

/// <summary>Body of POST /tenants/{tenantId}/plan-change.</summary>
public sealed record AdminPlanChangeRequest
{
    [Required, MaxLength(32)]
    public required string PlanCode { get; init; }

    /// <summary>Why the operator performs the action (5-500 characters); stored in the audit trail.</summary>
    [Required, MinLength(BillingAdminActor.MinReasonLength), MaxLength(BillingAdminActor.MaxReasonLength)]
    public required string Reason { get; init; }
}
