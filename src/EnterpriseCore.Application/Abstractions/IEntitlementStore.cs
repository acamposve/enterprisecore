using EnterpriseCore.Application.Tenancy;
using EnterpriseCore.Domain.Entitlements;

namespace EnterpriseCore.Application.Abstractions;

/// <summary>
/// Resultado de intentar revocar. Distingue "no existía" de "ya estaba revocado" para que la API
/// pueda ser idempotente sin inventar éxito.
/// </summary>
public sealed record RevocationWriteResult(bool Revoked, bool AlreadyRevoked, EntitlementVersion? Version)
{
    public static RevocationWriteResult NotFound() => new(false, false, null);

    public static RevocationWriteResult AlreadyRevokedResult(EntitlementVersion version) => new(false, true, version);

    public static RevocationWriteResult RevokedNow(EntitlementVersion version) => new(true, false, version);
}

/// <summary>
/// Almacén de entitlements: concesión, vigencia, revocación y versión por ámbito.
/// </summary>
public interface IEntitlementStore
{
    Task<Entitlement?> FindForCapabilityAsync(
        TenantScope scope,
        Guid customerAccountId,
        Guid tenantId,
        string capability,
        CancellationToken cancellationToken);

    /// <summary>
    /// Versión conocida del entitlement. <c>null</c> si el entitlement no existe o no es visible en el ámbito.
    /// </summary>
    Task<EntitlementVersion?> GetVersionAsync(TenantScope scope, Guid entitlementId, CancellationToken cancellationToken);

    Task<RevocationWriteResult> RevokeAsync(
        TenantScope scope,
        Guid entitlementId,
        Guid actorSubjectId,
        RevocationReason reason,
        DateTimeOffset revokedAt,
        CancellationToken cancellationToken);
}
