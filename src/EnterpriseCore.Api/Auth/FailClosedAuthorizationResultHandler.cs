using EnterpriseCore.Api.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;

namespace EnterpriseCore.Api.Auth;

/// <summary>
/// Autorización fallar-cerrada del borde HTTP:
/// <list type="bullet">
///   <item>sin token o sin claim de sujeto → 401,</item>
///   <item>autenticado pero sin permiso → 403,</item>
///   <item>cuerpo de error genérico, sin detalles internos.</item>
/// </list>
/// </summary>
public sealed class FailClosedAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _defaultHandler = new();

    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        ArgumentNullException.ThrowIfNull(next);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(authorizeResult);

        var hasSubject = SubjectPrincipal.TryGetSubjectId(context.User, out _);

        if (authorizeResult.Challenged || (authorizeResult.Forbidden && !hasSubject))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new ErrorResponse("unauthorized")).ConfigureAwait(false);
            return;
        }

        if (authorizeResult.Forbidden)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new ErrorResponse("forbidden")).ConfigureAwait(false);
            return;
        }

        await _defaultHandler.HandleAsync(next, context, policy, authorizeResult).ConfigureAwait(false);
    }
}
