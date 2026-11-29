namespace EnterpriseCore.Domain.Authorizations;

/// <summary>
/// Ámbito de una membership: cuenta de cliente, tenant u organización.
/// </summary>
public readonly record struct MembershipScope
{
    private MembershipScope(MembershipScopeType type, Guid scopeId)
    {
        Type = type;
        ScopeId = scopeId;
    }

    public MembershipScopeType Type { get; }

    public Guid ScopeId { get; }

    public static MembershipScope ForCustomerAccount(Guid customerAccountId) =>
        Create(MembershipScopeType.CustomerAccount, customerAccountId, nameof(customerAccountId));

    public static MembershipScope ForTenant(Guid tenantId) =>
        Create(MembershipScopeType.Tenant, tenantId, nameof(tenantId));

    public static MembershipScope ForOrganization(Guid organizationId) =>
        Create(MembershipScopeType.Organization, organizationId, nameof(organizationId));

    /// <summary>
    /// Reconstruye el ámbito desde los valores persistidos (tipo textual + identificador).
    /// </summary>
    public static MembershipScope FromPersisted(MembershipScopeType type, Guid scopeId) => type switch
    {
        MembershipScopeType.CustomerAccount => ForCustomerAccount(scopeId),
        MembershipScopeType.Tenant => ForTenant(scopeId),
        MembershipScopeType.Organization => ForOrganization(scopeId),
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Tipo de ámbito de membership no soportado."),
    };

    private static MembershipScope Create(MembershipScopeType type, Guid scopeId, string parameterName)
    {
        if (scopeId == Guid.Empty)
        {
            throw new ArgumentException("El identificador del ámbito es obligatorio.", parameterName);
        }

        return new MembershipScope(type, scopeId);
    }

    public override string ToString() => $"{Type}:{ScopeId:D}";
}
