using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.Infrastructure.Security;
using Buildy.Modules.AI.Application.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Buildy.Api.Endpoints.Ai;

/// <summary>Registers Laby AI draft-generation and usage endpoints.</summary>
public static class AiEndpoints
{
    /// <summary>Maps the AI API routes.</summary>
    public static IEndpointRouteBuilder MapAiEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var ai = endpoints.MapGroup("/api/ai").WithTags("Laby AI");

        ai.MapPost("/site-drafts", async Task<Results<
            Ok<AiSiteDraftProposal>,
            ProblemHttpResult>> (
            AiSiteDraftRequest request,
            IAiSiteDraftService service,
            CancellationToken cancellationToken) =>
        {
            var result = await service.GenerateAsync(request, cancellationToken);
            if (result.Succeeded)
            {
                return TypedResults.Ok(result.Proposal!);
            }

            var limit = result.Limit!;
            return TypedResults.Problem(
                statusCode: StatusCodes.Status429TooManyRequests,
                title: "Monthly AI generation limit reached",
                detail: limit.Reason ?? "The current plan does not allow another AI generation.",
                extensions: new Dictionary<string, object?>
                {
                    ["current"] = limit.Current,
                    ["maximum"] = limit.Maximum
                });
        })
            .WithName("GenerateAiSiteDraft")
            .WithSummary("Generate a website draft with Laby AI")
            .WithDescription("Returns a proposed site structure and copy for review. The proposal is never saved or published by this endpoint.")
            .RequirePermission(Permissions.AiUse)
            .Produces<AiSiteDraftProposal>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        ai.MapGet("/usage", async Task<Ok<AiUsageSummary>> (
            IAiSiteDraftService service,
            CancellationToken cancellationToken) =>
        {
            var usage = await service.GetUsageAsync(cancellationToken);
            return TypedResults.Ok(usage);
        })
            .WithName("GetAiUsage")
            .WithSummary("Get monthly Laby AI usage")
            .WithDescription("Returns the authenticated tenant's current monthly AI usage and the next reset time.")
            .RequirePermission(Permissions.AiUse)
            .Produces<AiUsageSummary>();

        return endpoints;
    }
}
