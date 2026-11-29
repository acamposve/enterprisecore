using EnterpriseCore.Domain.Decisions;
using EnterpriseCore.Domain.Entitlements;

namespace EnterpriseCore.Application.Entitlements;

/// <summary>
/// Petición de revocación. El sujeto autorizante viene del token, no del cuerpo.
/// </summary>
public sealed record RevokeEntitlementCommand(
    Guid SubjectId,
    Guid CustomerAccountId,
    Guid TenantId,
    Guid? OrganizationId,
    Guid EntitlementId,
    RevocationReason Reason);

/// <summary>
/// Resultado de una revocación. La denegación siempre lleva un <see cref="DecisionReason"/> explícito
/// para poder registrarla en auditoría.
/// </summary>
public sealed record RevokeEntitlementResult(
    bool Revoked,
    bool AlreadyRevoked,
    DecisionReason? DenialReason,
    EntitlementVersion? Version)
{
    public static RevokeEntitlementResult Denied(DecisionReason reason) => new(false, false, reason, null);

    public static RevokeEntitlementResult NotFound() => new(false, false, DecisionReason.EntitlementNotFound, null);

    public static RevokeEntitlementResult RevokedNow(EntitlementVersion version) => new(true, false, null, version);

    public static RevokeEntitlementResult AlreadyRevokedResult(EntitlementVersion version) => new(false, true, null, version);
}
