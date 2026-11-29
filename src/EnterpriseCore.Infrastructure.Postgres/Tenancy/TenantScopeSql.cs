using System.Text;
using EnterpriseCore.Application.Tenancy;

namespace EnterpriseCore.Infrastructure.Postgres.Tenancy;

/// <summary>
/// Traduce un <see cref="TenantScope"/> al contexto de transacción que espera el esquema autorizado:
/// <c>select set_config('request.jwt.claims', '{...}', true)</c>.
/// <para>
/// Por qué <c>is_local = true</c> y no <c>SET</c>: con PgBouncer en <c>transaction pooling</c> (y el
/// pooler de Supabase) una variable de sesión sobrevive a la transacción y la hereda la siguiente
/// petición que caiga en el mismo backend enlazado, es decir otro usuario con otro tenant. El tercer
/// argumento de <c>set_config</c> es la versión parametrizable de <c>SET LOCAL</c>: PostgreSQL lo
/// descarta en COMMIT/ROLLBACK.
/// </para>
/// <para>
/// Las claims se construyen solo con UUID ya validados y claves constantes, así que el literal no puede
/// inyectar SQL; aun así se envia como literal porque <c>set_config</c> lo exige en el segundo argumento
/// del comando de contexto (y este ejecutor no admite parámetros en esa posición).
/// </para>
/// </summary>
public static class TenantScopeSql
{
    public const string ClaimsSetting = "request.jwt.claims";

    public const string SubjectClaim = "sub";

    public const string CustomerAccountClaim = "core_customer_account_id";

    public const string TenantClaim = "core_tenant_id";

    public const string OrganizationClaim = "core_organization_id";

    /// <summary>
    /// Sentencias que fijan el contexto del ámbito. Un ámbito incompleto se rechaza antes de generar
    /// nada: no existe un contexto "parcial" válido.
    /// </summary>
    public static IReadOnlyList<string> BuildCommands(TenantScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return [BuildSetClaims(scope)];
    }

    /// <summary>
    /// JSON de claims del ámbito: <c>sub</c> más las claves que el ámbito exige. Las claves ausentes no
    /// se escriben (no se envían como null), de modo que el contexto no puede fingir un ámbito.
    /// </summary>
    public static string BuildClaimsJson(TenantScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);

        var builder = new StringBuilder(160);
        builder.Append('{');

        var needsComma = false;

        if (scope.RequiredParts.HasFlag(TenantScopePart.Subject))
        {
            AppendClaim(builder, ref needsComma, SubjectClaim, scope.SubjectId);
        }

        if (scope.RequiredParts.HasFlag(TenantScopePart.CustomerAccount))
        {
            AppendClaim(builder, ref needsComma, CustomerAccountClaim, scope.CustomerAccountId);
        }

        if (scope.RequiredParts.HasFlag(TenantScopePart.Tenant))
        {
            AppendClaim(builder, ref needsComma, TenantClaim, scope.TenantId);
        }

        if (scope.RequiredParts.HasFlag(TenantScopePart.Organization))
        {
            if (scope.OrganizationId is not { } organizationId || organizationId == Guid.Empty)
            {
                throw new IncompleteTenantScopeException(TenantScopePart.Organization);
            }

            AppendClaim(builder, ref needsComma, OrganizationClaim, organizationId);
        }

        builder.Append('}');
        return builder.ToString();
    }

    private static string BuildSetClaims(TenantScope scope) =>
        $"select set_config('{ClaimsSetting}', '{BuildClaimsJson(scope)}', true)";

    private static void AppendClaim(StringBuilder builder, ref bool needsComma, string claim, Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException($"La claim {claim} requiere un identificador válido.", nameof(value));
        }

        if (needsComma)
        {
            builder.Append(',');
        }

        builder.Append('"').Append(claim).Append("\":\"").Append(value.ToString("D")).Append('"');
        needsComma = true;
    }
}
