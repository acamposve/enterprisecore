namespace EnterpriseCore.Application.Decisions;

/// <summary>
/// Catálogo de capacidades de alto riesgo. El esquema de datos autorizado no marca el riesgo en la
/// base (<c>core.entitlement</c> solo tiene <c>feature_key</c>), así que el marcado es configuración
/// de despliegue: <c>EnterpriseCore:DecisionCache:HighRiskFeatures</c>.
/// Una capacidad de alto riesgo nunca se cachea: <c>CacheMaxAgeSeconds = 0</c>.
/// </summary>
public sealed class HighRiskFeatures
{
    private readonly HashSet<string> _features;

    public HighRiskFeatures(IEnumerable<string>? features = null)
    {
        _features = features is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : new HashSet<string>(features.Where(feature => !string.IsNullOrWhiteSpace(feature)), StringComparer.Ordinal);
    }

    public static HighRiskFeatures None { get; } = new();

    public IReadOnlyCollection<string> Features => _features;

    public bool IsHighRisk(string? featureKey) =>
        !string.IsNullOrWhiteSpace(featureKey) && _features.Contains(featureKey);
}
