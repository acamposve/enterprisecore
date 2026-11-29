namespace EnterpriseCore.Application.Tenancy;

/// <summary>
/// Parámetros de ámbito que un <see cref="TenantScope"/> debe portar. Se declaran explícitamente por
/// operación: no hay ámbitos opcionales silenciosos.
/// </summary>
[Flags]
public enum TenantScopePart
{
    None = 0,
    Subject = 1,
    CustomerAccount = 2,
    Tenant = 4,
    Organization = 8,
}
