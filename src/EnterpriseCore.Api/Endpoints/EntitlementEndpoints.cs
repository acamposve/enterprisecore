using System.Security.Claims;
using EnterpriseCore.Api.Auth;
using EnterpriseCore.Api.Contracts;
using EnterpriseCore.Application.Entitlements;
using EnterpriseCore.Domain.Decisions;
using EnterpriseCore.Domain.Entitlements;
using Microsoft.AspNetCore.Http.HttpResults;

namespace EnterpriseCore.Api.Endpoints;

public static class EntitlementEndpoints
{
    public static IEndpointRouteBuilder MapEntitlementEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapPost("/v1/entitlements/{id:guid}/revoke", RevokeAsync)
            .RequireAuthorization(DecisionEndpoints.SubjectPolicy)
            .WithName("RevokeEntitlement");

        return endpoints;
    }

    private static async Task<IResult> RevokeAsync(
        Guid id,
        RevokeEntitlementRequestDto request,
        ClaimsPrincipal user,
        RevokeEntitlementHandler handler,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!SubjectPrincipal.TryGetSubjectId(user, out var subjectId))
        {
            return TypedResults.Json(new ErrorResponse("unauthorized"), statusCode: StatusCodes.Status401Unauthorized);
        }

        if (request.CustomerAccountId is not { } customerAccountId || customerAccountId == Guid.Empty ||
            request.TenantId is not { } tenantId || tenantId == Guid.Empty ||
            !Enum.TryParse<RevocationReason>(request.Reason, ignoreCase: true, out var reason) ||
            !Enum.IsDefined(reason))
        {
            return TypedResults.Json(new ErrorResponse("invalid_request"), statusCode: StatusCodes.Status400BadRequest);
        }

        var command = new RevokeEntitlementCommand(
            subjectId,
            customerAccountId,
            tenantId,
            request.OrganizationId,
            id,
            reason);

        var result = await handler.HandleAsync(command, cancellationToken).ConfigureAwait(false);

        if (result.Revoked || result.AlreadyRevoked)
        {
            return Results.Ok(new RevokeEntitlementResponse(result.Revoked, result.AlreadyRevoked, result.Version?.Value));
        }

        return result.DenialReason == DecisionReason.EntitlementNotFound
            ? TypedResults.Json(new ErrorResponse("not_found"), statusCode: StatusCodes.Status404NotFound)
            : TypedResults.Json(new ErrorResponse("forbidden"), statusCode: StatusCodes.Status403Forbidden);
    }
}
