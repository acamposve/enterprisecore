using EnterpriseCore.Application.Abstractions;

namespace EnterpriseCore.Infrastructure.Postgres.Data;

/// <summary>
/// Envoltorio único para señalar indisponibilidad del almacén. La capa de aplicación lo convierte en
/// decisión denegada; cualquier otro error sigue siendo un fallo real y no se disfraza.
/// </summary>
internal static class PostgresErrors
{
    public static CoreStoreUnavailableException Unavailable(string operation, Exception innerException) =>
        new($"El almacén del Core no está disponible al ejecutar '{operation}'.", innerException);
}
