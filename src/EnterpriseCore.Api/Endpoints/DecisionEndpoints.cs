using System.Security.Claims;
using EnterpriseCore.Api.Auth;
using EnterpriseCore.Api.Contracts;
using EnterpriseCore.Application.Decisions;
using Microsoft.AspNetCore.Http.HttpResults;

namespace EnterpriseCore.Api.Endpoints;

public static class DecisionEndpoints
{
    public const string SubjectPolicy = "subject";

    public static IEndpointRouteBuilder MapDecisionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapPost("/v1/decisions", EvaluateDecisionAsync)
            .RequireAuthorization(SubjectPolicy)
            .WithName("EvaluateDecision");

        return endpoints;
    }

    private static async Task<IResult> EvaluateDecisionAsync(
        DecisionRequestDto request,
        ClaimsPrincipal user,
        IDecisionService decisions,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!SubjectPrincipal.TryGetSubjectId(user, out var subjectId))
        {
            return TypedResults.Json(new ErrorResponse("unauthorized"), statusCode: StatusCodes.Status401Unauthorized);
        }

        if (request.CustomerAccountId is not { } customerAccountId || customerAccountId == Guid.Empty ||
            request.TenantId is not { } tenantId || tenantId == Guid.Empty ||
            string.IsNullOrWhiteSpace(request.Capability))
        {
            return TypedResults.Json(new ErrorResponse("invalid_request"), statusCode: StatusCodes.Status400BadRequest);
        }

        var decision = await decisions.EvaluateAsync(
            new DecisionRequest(subjectId, customerAccountId, tenantId, request.OrganizationId, request.Capability),
            cancellationToken).ConfigureAwait(false);

        var response = new DecisionResponse(
            decision.IsAllowed,
            decision.Reason.ToString(),
            decision.Version?.Value,
            decision.CacheMaxAgeSeconds);

        return decision.IsAllowed
            ? Results.Ok(response)
            : TypedResults.Json(response, statusCode: StatusCodes.Status403Forbidden);
    }
}
