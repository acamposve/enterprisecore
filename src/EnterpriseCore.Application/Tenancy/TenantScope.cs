namespace EnterpriseCore.Application.Tenancy;

/// <summary>
/// Contexto de ámbito que acompaña a toda operación contra el almacén de datos.
/// La infraestructura lo traduce a <c>SET LOCAL</c> dentro de una transacción explícita, de modo que
/// el contexto nunca sobrevive al commit/rollback ni se filtra entre conexiones reutilizadas.
/// </summary>
public sealed class TenantScope
{
    private TenantScope(
        TenantScopePart requiredParts,
        Guid subjectId,
        Guid customerAccountId,
        Guid tenantId,
        Guid? organizationId)
    {
        RequiredParts = requiredParts;
        SubjectId = subjectId;
        CustomerAccountId = customerAccountId;
        TenantId = tenantId;
        OrganizationId = organizationId;
    }

    /// <summary>Parámetros exigidos por esta operación.</summary>
    public TenantScopePart RequiredParts { get; }

    public Guid SubjectId { get; }

    public Guid CustomerAccountId { get; }

    public Guid TenantId { get; }

    public Guid? OrganizationId { get; }

    public bool HasOrganization => OrganizationId is not null;

    /// <summary>
    /// Ámbito mínimo para operaciones de identidad propia del sujeto (espejo de identidad y memberships):
    /// solo se exige la claim <c>sub</c>.
    /// </summary>
    public static TenantScope ForSubject(Guid subjectId) =>
        Create(TenantScopePart.Subject, subjectId, customerAccountId: Guid.Empty, tenantId: Guid.Empty, organizationId: null);

    /// <summary>
    /// Ámbito de cuenta de cliente: para operaciones que abarcan todos los tenants de la cuenta
    /// (por ejemplo, listar los tenants a los que el sujeto tiene acceso).
    /// </summary>
    public static TenantScope ForAccount(Guid subjectId, Guid customerAccountId) =>
        Create(
            TenantScopePart.Subject | TenantScopePart.CustomerAccount,
            subjectId,
            customerAccountId,
            tenantId: Guid.Empty,
            organizationId: null);

    /// <summary>Ámbito limitado al tenant (sin organización).</summary>
    public static TenantScope ForTenant(Guid subjectId, Guid customerAccountId, Guid tenantId) =>
        Create(
            TenantScopePart.Subject | TenantScopePart.CustomerAccount | TenantScopePart.Tenant,
            subjectId,
            customerAccountId,
            tenantId,
            organizationId: null);

    /// <summary>Ámbito que incluye la organización; los cuatro parámetros son obligatorios.</summary>
    public static TenantScope ForOrganization(Guid subjectId, Guid customerAccountId, Guid tenantId, Guid organizationId) =>
        Create(
            TenantScopePart.Subject | TenantScopePart.CustomerAccount | TenantScopePart.Tenant | TenantScopePart.Organization,
            subjectId,
            customerAccountId,
            tenantId,
            organizationId);

    private static TenantScope Create(
        TenantScopePart requiredParts,
        Guid subjectId,
        Guid customerAccountId,
        Guid tenantId,
        Guid? organizationId)
    {
        if (requiredParts.HasFlag(TenantScopePart.Organization) && organizationId is null)
        {
            throw new IncompleteTenantScopeException(TenantScopePart.Organization);
        }

        if (organizationId is { } organization && organization == Guid.Empty)
        {
            throw new IncompleteTenantScopeException(TenantScopePart.Organization);
        }

        var present = TenantScopePart.None;
        if (subjectId != Guid.Empty)
        {
            present |= TenantScopePart.Subject;
        }

        if (customerAccountId != Guid.Empty)
        {
            present |= TenantScopePart.CustomerAccount;
        }

        if (tenantId != Guid.Empty)
        {
            present |= TenantScopePart.Tenant;
        }

        if (organizationId is not null)
        {
            present |= TenantScopePart.Organization;
        }

        var missing = requiredParts & ~present;
        if (missing != TenantScopePart.None)
        {
            throw new IncompleteTenantScopeException(missing);
        }

        return new TenantScope(requiredParts, subjectId, customerAccountId, tenantId, organizationId);
    }
}
