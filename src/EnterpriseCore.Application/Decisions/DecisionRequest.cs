using EnterpriseCore.Application.Tenancy;

namespace EnterpriseCore.Application.Decisions;

/// <summary>
/// Petición de decisión. El sujeto nunca viene del cuerpo de la petición HTTP: lo aporta el token validado.
/// </summary>
public sealed record DecisionRequest(
    Guid SubjectId,
    Guid CustomerAccountId,
    Guid TenantId,
    Guid? OrganizationId,
    string Capability)
{
    public bool HasOrganization => OrganizationId is { } organization && organization != Guid.Empty;

    /// <summary>
    /// Ámbito exigido por la evaluación. Con organización se exigen los cuatro parámetros; sin ella,
    /// el ámbito es explícitamente de tenant.
    /// </summary>
    public TenantScope CreateTenantScope() =>
        HasOrganization && OrganizationId is { } organization
            ? TenantScope.ForOrganization(SubjectId, CustomerAccountId, TenantId, organization)
            : TenantScope.ForTenant(SubjectId, CustomerAccountId, TenantId);
}
