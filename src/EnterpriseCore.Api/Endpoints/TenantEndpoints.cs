using System.Security.Claims;
using EnterpriseCore.Api.Auth;
using EnterpriseCore.Api.Contracts;
using EnterpriseCore.Application.Tenants;
using Microsoft.AspNetCore.Http.HttpResults;

namespace EnterpriseCore.Api.Endpoints;

public static class TenantEndpoints
{
    public static IEndpointRouteBuilder MapTenantEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGet("/v1/tenants", ListVisibleTenantsAsync)
            .RequireAuthorization(DecisionEndpoints.SubjectPolicy)
            .WithName("ListVisibleTenants");

        return endpoints;
    }

    private static async Task<IResult> ListVisibleTenantsAsync(
        Guid? customerAccountId,
        ClaimsPrincipal user,
        ListVisibleTenantsHandler handler,
        CancellationToken cancellationToken)
    {
        if (!SubjectPrincipal.TryGetSubjectId(user, out var subjectId))
        {
            return TypedResults.Json(new ErrorResponse("unauthorized"), statusCode: StatusCodes.Status401Unauthorized);
        }

        // La cuenta de cliente es ámbito explícito: las políticas del esquema leen el contexto de
        // cuenta y el rol de ejecución no puede enumerar las cuentas de un sujeto.
        if (customerAccountId is not { } accountId || accountId == Guid.Empty)
        {
            return TypedResults.Json(new ErrorResponse("invalid_request"), statusCode: StatusCodes.Status400BadRequest);
        }

        var tenants = await handler.HandleAsync(subjectId, accountId, cancellationToken).ConfigureAwait(false);

        var summaries = tenants
            .Select(tenant => new TenantSummary(
                tenant.TenantId,
                tenant.CustomerAccountId,
                tenant.TenantName,
                tenant.EntitlementVersionValue,
                tenant.Capabilities))
            .ToArray();

        return Results.Ok(summaries);
    }
}
