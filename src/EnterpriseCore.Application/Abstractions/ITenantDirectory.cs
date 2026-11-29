using EnterpriseCore.Application.Tenancy;
using EnterpriseCore.Domain.Tenants;

namespace EnterpriseCore.Application.Abstractions;

/// <summary>
/// Tenant visible para un sujeto: requiere membership y entitlement vigente.
/// </summary>
public sealed record VisibleTenant(
    Guid CustomerAccountId,
    Guid TenantId,
    string TenantName,
    int EntitlementVersionValue,
    IReadOnlyList<string> Capabilities);

/// <summary>
/// Directorio de tenants y organizaciones. Toda lectura con ámbito exige un <see cref="TenantScope"/> completo.
/// </summary>
public interface ITenantDirectory
{
    Task<Tenant?> FindTenantAsync(TenantScope scope, Guid tenantId, CancellationToken cancellationToken);

    Task<Organization?> FindOrganizationAsync(TenantScope scope, Guid organizationId, CancellationToken cancellationToken);

    /// <summary>
    /// Tenants de la cuenta a los que el sujeto tiene acceso por membership, con las claves de producto
    /// vigentes. Debe invocarse con un ámbito de cuenta (sujeto + cuenta de cliente).
    /// </summary>
    Task<IReadOnlyList<VisibleTenant>> ListVisibleTenantsAsync(
        TenantScope scope,
        Guid customerAccountId,
        CancellationToken cancellationToken);
}
