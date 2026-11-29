using EnterpriseCore.Domain;
using EnterpriseCore.Domain.Authorizations;
using EnterpriseCore.Domain.Entitlements;

namespace EnterpriseCore.Infrastructure.Postgres.Data;

/// <summary>
/// Conversión entre los valores persistidos por el esquema autorizado y los enums del dominio.
/// Un valor desconocido es un error de datos, no un valor por defecto.
/// </summary>
internal static class PostgresMapping
{
    /// <summary><c>core.*.state</c>: Active / Suspended / Closed.</summary>
    public static LifecycleStatus ToLifecycleStatus(string value) => value switch
    {
        "Active" => LifecycleStatus.Active,
        "Suspended" => LifecycleStatus.Suspended,
        "Closed" => LifecycleStatus.Archived,
        _ => throw new InvalidOperationException($"Estado desconocido en la base: '{value}'."),
    };

    /// <summary><c>core.identity_subject.is_active</c>.</summary>
    public static SubjectStatus ToSubjectStatus(bool isActive) =>
        isActive ? SubjectStatus.Active : SubjectStatus.Blocked;

    /// <summary><c>core.membership.role</c>: owner / admin / member / viewer.</summary>
    public static MembershipRole ToMembershipRole(string value) => value switch
    {
        "owner" => MembershipRole.Owner,
        "admin" => MembershipRole.Admin,
        "member" => MembershipRole.Member,
        "viewer" => MembershipRole.Viewer,
        _ => throw new InvalidOperationException($"Rol de membership desconocido en la base: '{value}'."),
    };

    public static RevocationReason ToRevocationReason(string value) => value switch
    {
        "administrative" => RevocationReason.Administrative,
        "contract_ended" => RevocationReason.ContractEnded,
        "non_payment" => RevocationReason.NonPayment,
        "security_incident" => RevocationReason.SecurityIncident,
        "customer_request" => RevocationReason.CustomerRequest,
        _ => throw new InvalidOperationException($"Motivo de revocación desconocido en la base: '{value}'."),
    };

    public static string ToDatabaseValue(RevocationReason value) => value switch
    {
        RevocationReason.Administrative => "administrative",
        RevocationReason.ContractEnded => "contract_ended",
        RevocationReason.NonPayment => "non_payment",
        RevocationReason.SecurityIncident => "security_incident",
        RevocationReason.CustomerRequest => "customer_request",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Motivo de revocación no soportado."),
    };

    public static string ToDatabaseValue(MembershipScopeType value) => value switch
    {
        MembershipScopeType.CustomerAccount => "customer_account",
        MembershipScopeType.Tenant => "tenant",
        MembershipScopeType.Organization => "organization",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Tipo de ámbito de membership no soportado."),
    };

    /// <summary>
    /// <c>core.entitlement.version</c> es <c>bigint</c>; la versión de dominio es <c>int</c>.
    /// El cast es comprobado: una versión fuera de rango es un error de datos, nunca un truncamiento.
    /// </summary>
    public static EntitlementVersion ToEntitlementVersion(long value)
    {
        if (value < EntitlementVersion.InitialValue || value > int.MaxValue)
        {
            throw new InvalidOperationException(
                $"La versión de entitlement almacenada ({value}) está fuera del rango admitido.");
        }

        return EntitlementVersion.From((int)value);
    }
}
