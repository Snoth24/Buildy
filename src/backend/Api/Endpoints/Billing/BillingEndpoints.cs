using System.ComponentModel.DataAnnotations;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.Infrastructure.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Billing.Application.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Buildy.Api.Endpoints.Billing;

/// <summary>Registers tenant-scoped billing and subscription endpoints.</summary>
public static class BillingEndpoints
{
    /// <summary>Maps the billing API routes.</summary>
    public static IEndpointRouteBuilder MapBillingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var billing = endpoints.MapGroup("/api/billing").WithTags("Billing");

        billing.MapGet("/plans", async Task<Ok<IReadOnlyList<BillingPlanSummary>>> (
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            var plans = await service.GetPlansAsync(cancellationToken);
            return TypedResults.Ok(plans);
        })
            .WithName("GetBillingPlans")
            .WithSummary("List available plans")
            .WithDescription("Returns the published Free, Pro and Business plan catalog.")
            .Produces<IReadOnlyList<BillingPlanSummary>>();

        billing.MapGet("/subscription", async Task<Ok<BillingSubscriptionSummary>> (
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            var subscription = await service.GetCurrentSubscriptionAsync(cancellationToken);
            return TypedResults.Ok(subscription);
        })
            .WithName("GetCurrentSubscription")
            .WithSummary("Get the current tenant subscription")
            .WithDescription("Returns the authenticated tenant's plan, billing status and pending payment details.")
            .RequirePermission(Permissions.BillingManage)
            .Produces<BillingSubscriptionSummary>();

        billing.MapPut("/subscription", async Task<Results<
            Ok<BillingChangeResult>,
            Accepted<BillingChangeResult>,
            NotFound<ProblemDetails>,
            Conflict<ProblemDetails>,
            BadRequest<ProblemDetails>>> (
            ChangePlanRequest request,
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            var result = await service.ChangePlanAsync(request.PlanCode, cancellationToken);
            if (result.IsFailure)
            {
                var error = result.Error!;
                if (error.Code == "billing.plan_not_found")
                {
                    return TypedResults.NotFound(ToProblem(error, StatusCodes.Status404NotFound));
                }

                if (error.Code is "billing.payment_already_pending" or "billing.payment_not_pending")
                {
                    return TypedResults.Conflict(ToProblem(error, StatusCodes.Status409Conflict));
                }

                return TypedResults.BadRequest(ToProblem(error, StatusCodes.Status400BadRequest));
            }

            var change = result.Value!;
            return change.Payment is null
                ? TypedResults.Ok(change)
                : TypedResults.Accepted("/api/billing/subscription", change);
        })
            .WithName("ChangeBillingPlan")
            .WithSummary("Select or change the tenant plan")
            .WithDescription("Free plan changes apply immediately. Paid plans create a manual payment request and remain pending verification.")
            .RequirePermission(Permissions.BillingManage)
            .Produces<BillingChangeResult>()
            .Produces<BillingChangeResult>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        billing.MapPost("/subscription/renew", async Task<Results<
            Accepted<BillingPaymentSummary>,
            Conflict<ProblemDetails>,
            BadRequest<ProblemDetails>>> (
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            var result = await service.RequestRenewalAsync(cancellationToken);
            if (result.IsFailure)
            {
                var error = result.Error!;
                return error.Code == "billing.payment_already_pending"
                    ? TypedResults.Conflict(ToProblem(error, StatusCodes.Status409Conflict))
                    : TypedResults.BadRequest(ToProblem(error, StatusCodes.Status400BadRequest));
            }

            return TypedResults.Accepted("/api/billing/subscription", result.Value!);
        })
            .WithName("RequestSubscriptionRenewal")
            .WithSummary("Request a manual subscription renewal")
            .WithDescription("Creates a pending manual payment request for the current plan; the period advances after settlement.")
            .RequirePermission(Permissions.BillingManage)
            .Produces<BillingPaymentSummary>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        billing.MapPost("/subscription/cancel", async Task<Results<
            Ok<BillingSubscriptionSummary>,
            Conflict<ProblemDetails>,
            BadRequest<ProblemDetails>>> (
            IBillingService service,
            CancellationToken cancellationToken) =>
        {
            var result = await service.CancelAtPeriodEndAsync(cancellationToken);
            if (result.IsFailure)
            {
                var error = result.Error!;
                return error.Code == "billing.payment_already_pending"
                    ? TypedResults.Conflict(ToProblem(error, StatusCodes.Status409Conflict))
                    : TypedResults.BadRequest(ToProblem(error, StatusCodes.Status400BadRequest));
            }

            return TypedResults.Ok(result.Value!);
        })
            .WithName("CancelSubscription")
            .WithSummary("Schedule subscription cancellation")
            .WithDescription("Keeps the paid plan active until the end of the current billing period.")
            .RequirePermission(Permissions.BillingManage)
            .Produces<BillingSubscriptionSummary>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return endpoints;
    }

    private static ProblemDetails ToProblem(Error error, int statusCode) =>
        new()
        {
            Status = statusCode,
            Title = error.Code,
            Detail = error.Description
        };
}

/// <summary>Payload selecting a plan by its stable catalog code.</summary>
public sealed record ChangePlanRequest
{
    /// <summary>One of the plan codes returned by GET /api/billing/plans.</summary>
    [Required, MaxLength(32)]
    public required string PlanCode { get; init; }
}
