using EnterpriseCore.Application.Abstractions;
using EnterpriseCore.Application.Tenancy;

namespace EnterpriseCore.Application.Tenants;

/// <summary>
/// Tenants visibles para el sujeto autenticado dentro de una cuenta de cliente concreta.
/// El esquema autorizado no permite enumerar las cuentas de un sujeto con el rol de ejecución (la
/// política de lectura exige <c>core_customer_account_id</c> en el contexto), así que la cuenta es
/// parte explícita del ámbito y su ausencia devuelve lista vacía en lugar de adivinar.
/// </summary>
public sealed class ListVisibleTenantsHandler
{
    private readonly ISubjectStore _subjects;
    private readonly ITenantDirectory _tenantDirectory;

    public ListVisibleTenantsHandler(ISubjectStore subjects, ITenantDirectory tenantDirectory)
    {
        ArgumentNullException.ThrowIfNull(subjects);
        ArgumentNullException.ThrowIfNull(tenantDirectory);

        _subjects = subjects;
        _tenantDirectory = tenantDirectory;
    }

    public async Task<IReadOnlyList<VisibleTenant>> HandleAsync(
        Guid subjectId,
        Guid customerAccountId,
        CancellationToken cancellationToken)
    {
        if (subjectId == Guid.Empty || customerAccountId == Guid.Empty)
        {
            return [];
        }

        var subject = await _subjects.FindAsync(subjectId, cancellationToken).ConfigureAwait(false);
        if (subject is null || subject.IsBlocked)
        {
            return [];
        }

        var scope = TenantScope.ForAccount(subjectId, customerAccountId);
        return await _tenantDirectory.ListVisibleTenantsAsync(scope, customerAccountId, cancellationToken).ConfigureAwait(false);
    }
}
