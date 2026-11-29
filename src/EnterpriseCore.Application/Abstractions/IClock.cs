namespace EnterpriseCore.Application.Abstractions;

/// <summary>
/// Reloj inyectable para que las reglas de vigencia y de TTL sean verificables.
/// </summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
