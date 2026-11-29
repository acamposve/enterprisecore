using EnterpriseCore.Domain.Entitlements;

namespace EnterpriseCore.Domain.Decisions;

/// <summary>
/// Resultado inmutable de una evaluación de acceso. Por defecto es denegada (fail-closed):
/// solo <see cref="Allow"/> construye una decisión permitida.
/// </summary>
public sealed class EntitlementDecision
{
    private EntitlementDecision(
        bool isAllowed,
        DecisionReason reason,
        Guid? entitlementId,
        EntitlementVersion? version,
        int cacheMaxAgeSeconds)
    {
        if (isAllowed != (reason == DecisionReason.Allowed))
        {
            throw new ArgumentException("Una decisión permitida debe tener motivo Allowed y viceversa.", nameof(reason));
        }

        if (isAllowed && entitlementId is null)
        {
            throw new ArgumentException("Una decisión permitida debe identificar su entitlement.", nameof(entitlementId));
        }

        if (isAllowed && version is null)
        {
            throw new ArgumentException("Una decisión permitida debe informar la versión de entitlement.", nameof(version));
        }

        if (cacheMaxAgeSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cacheMaxAgeSeconds), cacheMaxAgeSeconds, "El TTL de caché no puede ser negativo.");
        }

        IsAllowed = isAllowed;
        Reason = reason;
        EntitlementId = entitlementId;
        Version = version;
        CacheMaxAgeSeconds = cacheMaxAgeSeconds;
    }

    public bool IsAllowed { get; }

    public DecisionReason Reason { get; }

    public Guid? EntitlementId { get; }

    public EntitlementVersion? Version { get; }

    /// <summary>
    /// TTL que el servidor autoriza al cliente. El cliente nunca puede superarlo (ver política de caché).
    /// </summary>
    public int CacheMaxAgeSeconds { get; }

    public static EntitlementDecision Allow(Guid entitlementId, EntitlementVersion version, int cacheMaxAgeSeconds)
    {
        if (entitlementId == Guid.Empty)
        {
            throw new ArgumentException("El entitlement es obligatorio.", nameof(entitlementId));
        }

        return new EntitlementDecision(true, DecisionReason.Allowed, entitlementId, version, cacheMaxAgeSeconds);
    }

    public static EntitlementDecision Deny(DecisionReason reason)
    {
        if (reason == DecisionReason.Allowed)
        {
            throw new ArgumentException("Una denegación no puede tener motivo Allowed.", nameof(reason));
        }

        return new EntitlementDecision(false, reason, null, null, 0);
    }

    public EntitlementDecision WithCacheMaxAgeSeconds(int cacheMaxAgeSeconds) =>
        new(IsAllowed, Reason, EntitlementId, Version, cacheMaxAgeSeconds);
}
