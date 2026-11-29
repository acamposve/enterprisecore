namespace EnterpriseCore.Application.Tenancy;

/// <summary>
/// Se lanza cuando falta un parámetro de ámbito requerido. Es una excepción propia y explícita: el
/// ámbito incompleto nunca se degrada a un ámbito parcial.
/// </summary>
public sealed class IncompleteTenantScopeException : Exception
{
    public IncompleteTenantScopeException(TenantScopePart missingParts)
        : base($"Ámbito de tenant incompleto: faltan los parámetros {Describe(missingParts)}.")
    {
        MissingParts = missingParts;
    }

    public TenantScopePart MissingParts { get; }

    private static string Describe(TenantScopePart parts)
    {
        var names = new List<string>();
        if (parts.HasFlag(TenantScopePart.Subject))
        {
            names.Add("sub");
        }

        if (parts.HasFlag(TenantScopePart.CustomerAccount))
        {
            names.Add("core_customer_account_id");
        }

        if (parts.HasFlag(TenantScopePart.Tenant))
        {
            names.Add("core_tenant_id");
        }

        if (parts.HasFlag(TenantScopePart.Organization))
        {
            names.Add("core_organization_id");
        }

        return names.Count == 0 ? "ninguno" : string.Join(", ", names);
    }
}
