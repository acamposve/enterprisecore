namespace EnterpriseCore.Api.Auth;

/// <summary>
/// Configuración del emisor OIDC (Supabase Auth). No contiene secretos: la validación se hace contra la
/// metadata de descubrimiento y las claves públicas del emisor.
/// </summary>
public sealed class OidcOptions
{
    public const string SectionName = "Oidc";

    public string Authority { get; set; } = string.Empty;

    public string Audience { get; set; } = string.Empty;

    public bool RequireHttpsMetadata { get; set; } = true;

    /// <summary>
    /// Falla al arrancar si la configuración no permite validar tokens. Es preferible un arranque fallido a
    /// una API que acepta peticiones sin autoridad de identidad verificable.
    /// </summary>
    public void Validate()
    {
        if (!Uri.TryCreate(Authority, UriKind.Absolute, out var authorityUri))
        {
            throw new InvalidOperationException(
                "Configura Oidc:Authority (o la variable de entorno Oidc__Authority) con la URL absoluta del emisor OIDC de Supabase Auth.");
        }

        if (authorityUri.Scheme != Uri.UriSchemeHttps && RequireHttpsMetadata)
        {
            throw new InvalidOperationException(
                "Oidc:Authority debe usar https. Si es un emisor local de desarrollo, desactiva Oidc:RequireHttpsMetadata de forma explícita.");
        }
    }
}
