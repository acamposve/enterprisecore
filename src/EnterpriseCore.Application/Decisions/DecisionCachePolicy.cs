using System.Globalization;

namespace EnterpriseCore.Application.Decisions;

/// <summary>
/// Política de caché de decisiones. El cliente nunca cachea más de
/// <c>min(CacheMaxAgeSeconds del servidor, MaxTtlSeconds configurado)</c>, con techo duro de 60 s.
/// </summary>
public sealed class DecisionCachePolicy
{
    public const int DefaultMaxTtlSeconds = 15;

    public const int HardCeilingSeconds = 60;

    public const int DefaultServerMaxAgeSeconds = 30;

    private DecisionCachePolicy(int maxTtlSeconds, int serverMaxAgeSeconds, int configuredMaxTtlSeconds)
    {
        MaxTtlSeconds = maxTtlSeconds;
        ServerMaxAgeSeconds = serverMaxAgeSeconds;
        ConfiguredMaxTtlSeconds = configuredMaxTtlSeconds;
    }

    /// <summary>TTL máximo efectivo que el cliente puede aplicar.</summary>
    public int MaxTtlSeconds { get; }

    /// <summary>Valor que el servidor publica en <c>CacheMaxAgeSeconds</c> para capacidades normales.</summary>
    public int ServerMaxAgeSeconds { get; }

    /// <summary>Valor pedido en configuración, antes de recortar al techo duro.</summary>
    public int ConfiguredMaxTtlSeconds { get; }

    /// <summary>Indica que la configuración pedía más que el techo duro y fue recortada.</summary>
    public bool MaxTtlWasClamped => ConfiguredMaxTtlSeconds > MaxTtlSeconds;

    public static DecisionCachePolicy Create(
        int configuredMaxTtlSeconds = DefaultMaxTtlSeconds,
        int serverMaxAgeSeconds = DefaultServerMaxAgeSeconds)
    {
        if (configuredMaxTtlSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(configuredMaxTtlSeconds),
                configuredMaxTtlSeconds,
                "El TTL máximo configurado no puede ser negativo.");
        }

        if (serverMaxAgeSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(serverMaxAgeSeconds),
                serverMaxAgeSeconds,
                "El TTL publicado por el servidor no puede ser negativo.");
        }

        return new DecisionCachePolicy(
            Math.Min(configuredMaxTtlSeconds, HardCeilingSeconds),
            Math.Min(serverMaxAgeSeconds, HardCeilingSeconds),
            configuredMaxTtlSeconds);
    }

    /// <summary>
    /// TTL efectivo para una decisión. Cero significa "sin caché en ningún caso" (capacidades de alto riesgo).
    /// </summary>
    public TimeSpan EffectiveTtl(int serverCacheMaxAgeSeconds)
    {
        if (serverCacheMaxAgeSeconds <= 0)
        {
            return TimeSpan.Zero;
        }

        var seconds = Math.Min(serverCacheMaxAgeSeconds, MaxTtlSeconds);
        seconds = Math.Min(seconds, HardCeilingSeconds);
        return seconds <= 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(seconds);
    }

    public bool AllowsCaching(int serverCacheMaxAgeSeconds) => EffectiveTtl(serverCacheMaxAgeSeconds) > TimeSpan.Zero;

    public override string ToString() =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"DecisionCachePolicy(maxTtl={MaxTtlSeconds}s, serverMaxAge={ServerMaxAgeSeconds}s, configured={ConfiguredMaxTtlSeconds}s)");
}
