namespace EnterpriseCore.Domain;

/// <summary>
/// Ciclo de vida común de los registros de referencia del Core (cuenta de cliente, tenant, organización).
/// </summary>
public enum LifecycleStatus
{
    Active = 1,
    Suspended = 2,
    Archived = 3,
}
