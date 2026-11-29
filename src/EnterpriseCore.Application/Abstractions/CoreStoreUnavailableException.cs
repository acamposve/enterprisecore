namespace EnterpriseCore.Application.Abstractions;

/// <summary>
/// El almacén del que depende la decisión no está disponible (base caída, timeout, conexión rechazada).
/// La capa de aplicación lo traduce a una decisión denegada, nunca a una excepción que llegue al cliente.
/// </summary>
public sealed class CoreStoreUnavailableException : Exception
{
    public CoreStoreUnavailableException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
