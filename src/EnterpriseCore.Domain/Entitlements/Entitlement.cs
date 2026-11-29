using EnterpriseCore.Domain.Decisions;

namespace EnterpriseCore.Domain.Entitlements;

/// <summary>
/// Concesión de un producto (<c>feature_key</c>) a una cuenta de cliente, opcionalmente acotada a un
/// tenant, con vigencia, versión y revocación terminal.
/// <para>
/// <see cref="TenantId"/> nulo significa "aplica a toda la cuenta": el mismo grant sirve a todos sus
/// tenants, que es como el esquema autorizado modela una compra global.
/// </para>
/// </summary>
public sealed class Entitlement
{
    public Entitlement(
        Guid id,
        Guid customerAccountId,
        Guid? tenantId,
        string featureKey,
        DateTimeOffset effectiveFrom,
        DateTimeOffset? effectiveUntil,
        EntitlementVersion version,
        DateTimeOffset? revokedAt = null,
        Guid? revokedBy = null,
        RevocationReason? revocationReason = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("El identificador del entitlement es obligatorio.", nameof(id));
        }

        if (customerAccountId == Guid.Empty)
        {
            throw new ArgumentException("El entitlement debe pertenecer a una cuenta de cliente.", nameof(customerAccountId));
        }

        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException(
                "El tenant del entitlement es nulo (toda la cuenta) o un identificador válido.",
                nameof(tenantId));
        }

        if (string.IsNullOrWhiteSpace(featureKey))
        {
            throw new ArgumentException("La clave de producto del entitlement es obligatoria.", nameof(featureKey));
        }

        if (effectiveUntil is not null && effectiveUntil <= effectiveFrom)
        {
            throw new ArgumentException("La vigencia debe terminar después de empezar.", nameof(effectiveUntil));
        }

        if (revokedAt is null && (revokedBy is not null || revocationReason is not null))
        {
            throw new ArgumentException(
                "Un entitlement vigente no puede llevar marcas de revocación.",
                nameof(revokedAt));
        }

        Id = id;
        CustomerAccountId = customerAccountId;
        TenantId = tenantId;
        FeatureKey = featureKey.Trim();
        EffectiveFrom = effectiveFrom;
        EffectiveUntil = effectiveUntil;
        Version = version;
        RevokedAt = revokedAt;
        RevokedBy = revokedBy;
        RevocationReason = revocationReason;
    }

    public Guid Id { get; }

    public Guid CustomerAccountId { get; }

    /// <summary><c>null</c> = el grant cubre toda la cuenta de cliente.</summary>
    public Guid? TenantId { get; }

    public string FeatureKey { get; }

    public DateTimeOffset EffectiveFrom { get; }

    public DateTimeOffset? EffectiveUntil { get; }

    public EntitlementVersion Version { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public Guid? RevokedBy { get; private set; }

    public RevocationReason? RevocationReason { get; private set; }

    public bool IsRevoked => RevokedAt is not null;

    /// <summary>Un grant de cuenta completa aplica a cualquiera de sus tenants.</summary>
    public bool AppliesToTenant(Guid tenantId) => TenantId is null || TenantId == tenantId;

    /// <summary>
    /// Devuelve <c>null</c> si el entitlement está vigente en el instante indicado, o el motivo de
    /// denegación en caso contrario. Orden deliberado: revocación primero, luego la ventana.
    /// </summary>
    public DecisionReason? EvaluateAccess(DateTimeOffset now)
    {
        if (IsRevoked)
        {
            return DecisionReason.EntitlementRevoked;
        }

        if (now < EffectiveFrom)
        {
            return DecisionReason.EntitlementNotYetEffective;
        }

        if (EffectiveUntil is not null && now >= EffectiveUntil)
        {
            return DecisionReason.EntitlementExpired;
        }

        return null;
    }

    /// <summary>
    /// Revoca el entitlement. Idempotente: revocar algo ya revocado no cambia la versión y devuelve
    /// <c>false</c>. La revocación es terminal; volver a conceder exige un entitlement nuevo.
    /// </summary>
    public bool Revoke(Guid actorSubjectId, RevocationReason reason, DateTimeOffset revokedAt)
    {
        if (actorSubjectId == Guid.Empty)
        {
            throw new ArgumentException("El sujeto que revoca es obligatorio.", nameof(actorSubjectId));
        }

        if (IsRevoked)
        {
            return false;
        }

        RevokedAt = revokedAt;
        RevokedBy = actorSubjectId;
        RevocationReason = reason;
        Version = Version.Next();
        return true;
    }
}
