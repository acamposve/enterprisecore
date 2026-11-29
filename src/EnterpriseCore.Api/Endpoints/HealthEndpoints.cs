namespace EnterpriseCore.Api.Endpoints;

public static class HealthEndpoints
{
    /// <summary>
    /// Sonda de vida del proceso. No consulta la base a propósito: si el almacén no responde, la decisión
    /// ya falla cerrada y la sonda sigue distinguiendo "proceso vivo" de "proceso caído".
    /// </summary>
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGet("/health", () => Results.Ok(new { status = "ok" }))
            .AllowAnonymous()
            .WithName("Health");

        return endpoints;
    }
}
