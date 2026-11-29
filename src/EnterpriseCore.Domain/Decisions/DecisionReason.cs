namespace EnterpriseCore.Domain.Decisions;

/// <summary>
/// Motivo explícito de una decisión de acceso. Es un enum cerrado: el motivo nunca es texto libre.
/// Los valores se persisten en <c>core.audit_entry</c> y forman parte del contrato auditable.
/// </summary>
public enum DecisionReason
{
    Allowed = 0,

    InvalidRequest = 10,
    ScopeIncomplete = 11,

    SubjectNotFound = 20,
    SubjectBlocked = 21,

    MembershipMissing = 30,
    MembershipInactive = 31,

    TenantNotFound = 40,
    TenantNotBelongingToCustomerAccount = 41,
    OrganizationNotFound = 42,
    OrganizationNotBelongingToTenant = 43,

    EntitlementNotFound = 50,
    EntitlementRevoked = 51,
    EntitlementNotYetEffective = 53,
    EntitlementExpired = 54,
    EntitlementNotApplicableToTenant = 56,

    CoreUnavailable = 60,
    EntitlementVersionMismatch = 61,
    EntitlementVersionUnverifiable = 62,

    InsufficientCapability = 70,
}
