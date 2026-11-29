using System.Collections.Concurrent;
using EnterpriseCore.Application.Abstractions;
using EnterpriseCore.Domain.Decisions;
using EnterpriseCore.Domain.Entitlements;

namespace EnterpriseCore.Application.Decisions;

/// <summary>
/// Caché de decisión del lado cliente. Reglas duras:
/// <list type="bullet">
///   <item>solo se cachean permisos (una denegación se re-evalúa siempre);</item>
///   <item>el TTL es <c>min(CacheMaxAgeSeconds, MaxTtlSeconds)</c>; cero significa sin caché;</item>
///   <item>una entrada cacheada solo vale si su versión coincide con la versión conocida del entitlement;
///   si no coincide o no se puede verificar, se deniega.</item>
/// </list>
/// </summary>
public sealed class CachingDecisionService : IDecisionService
{
    private readonly IDecisionService _inner;
    private readonly IEntitlementStore _entitlements;
    private readonly DecisionCachePolicy _policy;
    private readonly IClock _clock;
    private readonly ConcurrentDictionary<DecisionCacheKey, CachedDecision> _cache = new();

    public CachingDecisionService(
        IDecisionService inner,
        IEntitlementStore entitlements,
        DecisionCachePolicy policy,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(entitlements);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(clock);

        _inner = inner;
        _entitlements = entitlements;
        _policy = policy;
        _clock = clock;
    }

    public async Task<EntitlementDecision> EvaluateAsync(DecisionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var key = DecisionCacheKey.From(request);

        if (_cache.TryGetValue(key, out var cached))
        {
            var now = _clock.UtcNow;
            if (cached.ExpiresAt > now)
            {
                var denial = await ValidateCachedAsync(key, request, cached, cancellationToken).ConfigureAwait(false);
                if (denial is not null)
                {
                    return denial;
                }

                var remainingSeconds = (int)Math.Floor((cached.ExpiresAt - now).TotalSeconds);
                return EntitlementDecision.Allow(
                    cached.EntitlementId,
                    cached.Version,
                    Math.Min(remainingSeconds, cached.ServerCacheMaxAgeSeconds));
            }

            _cache.TryRemove(key, out _);
        }

        var decision = await _inner.EvaluateAsync(request, cancellationToken).ConfigureAwait(false);

        if (!decision.IsAllowed)
        {
            _cache.TryRemove(key, out _);
            return decision;
        }

        if (decision.EntitlementId is { } entitlementId &&
            decision.Version is { } version &&
            _policy.AllowsCaching(decision.CacheMaxAgeSeconds))
        {
            var ttl = _policy.EffectiveTtl(decision.CacheMaxAgeSeconds);
            _cache[key] = new CachedDecision(entitlementId, version, decision.CacheMaxAgeSeconds, _clock.UtcNow + ttl);
        }

        return decision;
    }

    private async Task<EntitlementDecision?> ValidateCachedAsync(
        DecisionCacheKey key,
        DecisionRequest request,
        CachedDecision cached,
        CancellationToken cancellationToken)
    {
        EntitlementVersion? knownVersion;
        try
        {
            knownVersion = await _entitlements
                .GetVersionAsync(request.CreateTenantScope(), cached.EntitlementId, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (CoreStoreUnavailableException)
        {
            _cache.TryRemove(key, out _);
            return EntitlementDecision.Deny(DecisionReason.EntitlementVersionUnverifiable);
        }

        if (knownVersion is null)
        {
            _cache.TryRemove(key, out _);
            return EntitlementDecision.Deny(DecisionReason.EntitlementVersionMismatch);
        }

        if (knownVersion.Value != cached.Version)
        {
            _cache.TryRemove(key, out _);
            return EntitlementDecision.Deny(DecisionReason.EntitlementVersionMismatch);
        }

        return null;
    }

    private readonly record struct DecisionCacheKey(
        Guid SubjectId,
        Guid CustomerAccountId,
        Guid TenantId,
        Guid? OrganizationId,
        string Capability)
    {
        public static DecisionCacheKey From(DecisionRequest request) => new(
            request.SubjectId,
            request.CustomerAccountId,
            request.TenantId,
            request.HasOrganization ? request.OrganizationId : null,
            request.Capability?.Trim() ?? string.Empty);
    }

    private sealed record CachedDecision(
        Guid EntitlementId,
        EntitlementVersion Version,
        int ServerCacheMaxAgeSeconds,
        DateTimeOffset ExpiresAt);
}
