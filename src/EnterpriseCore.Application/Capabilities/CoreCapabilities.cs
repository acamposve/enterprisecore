namespace EnterpriseCore.Application.Capabilities;

/// <summary>
/// Capacidades propias del Core (no de producto). Se usan para autorizar operaciones administrativas
/// sobre entitlements a partir de la membership local del sujeto.
/// </summary>
public static class CoreCapabilities
{
    public const string EntitlementsAdmin = "core.entitlements.admin";
}
