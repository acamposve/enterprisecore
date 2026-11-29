using System.Globalization;

namespace EnterpriseCore.Domain.Entitlements;

/// <summary>
/// Versión entera creciente por ámbito de entitlement. Se incrementa en cada cambio
/// (concesión, suspensión, revocación) y permite invalidar decisiones cacheadas.
/// </summary>
public readonly record struct EntitlementVersion : IComparable<EntitlementVersion>
{
    public const int InitialValue = 1;

    private EntitlementVersion(int value) => Value = value;

    public int Value { get; }

    public static EntitlementVersion Initial => new(InitialValue);

    public static EntitlementVersion From(int value)
    {
        if (value < InitialValue)
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                value,
                "La versión de entitlement debe ser mayor o igual que 1.");
        }

        return new EntitlementVersion(value);
    }

    public EntitlementVersion Next() => new(checked(Value + 1));

    public int CompareTo(EntitlementVersion other) => Value.CompareTo(other.Value);

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);

    public static bool operator <(EntitlementVersion left, EntitlementVersion right) => left.Value < right.Value;

    public static bool operator >(EntitlementVersion left, EntitlementVersion right) => left.Value > right.Value;

    public static bool operator <=(EntitlementVersion left, EntitlementVersion right) => left.Value <= right.Value;

    public static bool operator >=(EntitlementVersion left, EntitlementVersion right) => left.Value >= right.Value;
}
