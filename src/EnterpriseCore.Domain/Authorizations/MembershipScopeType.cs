namespace EnterpriseCore.Domain.Authorizations;

/// <summary>
/// Tipo de ámbito al que se vincula una membership.
/// </summary>
public enum MembershipScopeType
{
    CustomerAccount = 1,
    Tenant = 2,
    Organization = 3,
}
