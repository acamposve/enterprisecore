using EnterpriseCore.Application.Abstractions;
using EnterpriseCore.Application.Tenancy;
using EnterpriseCore.Domain.Authorizations;
using EnterpriseCore.Infrastructure.Postgres.Data;
using EnterpriseCore.Infrastructure.Postgres.Tenancy;
using Npgsql;

namespace EnterpriseCore.Infrastructure.Postgres.Repositories;

/// <summary>
/// Memberships del sujeto (<c>core.membership</c>). El esquema guarda un ámbito por fila en tres columnas
/// mutuamente excluyentes, así que el tipo de ámbito se traduce a la columna correspondiente.
/// La política RLS permite al sujeto leer sus propias memberships.
/// </summary>
public sealed class NpgsqlMembershipStore : IMembershipStore
{
    private const string FindSql = """
        select m.id,
               m.subject_id,
               m.customer_account_id,
               m.tenant_id,
               m.organization_id,
               m.role,
               m.is_active
        from core.membership m
        where m.subject_id = @p_subject_id
          and m.is_active
          and (
                (@p_scope_type = 'customer_account' and m.customer_account_id = @p_scope_id)
             or (@p_scope_type = 'tenant' and m.tenant_id = @p_scope_id)
             or (@p_scope_type = 'organization' and m.organization_id = @p_scope_id)
          )
        order by m.created_at
        limit 1
        """;

    private readonly TenantScopeRunner _runner;

    public NpgsqlMembershipStore(TenantScopeRunner runner)
    {
        ArgumentNullException.ThrowIfNull(runner);
        _runner = runner;
    }

    public async Task<Membership?> FindAsync(Guid subjectId, MembershipScope scope, CancellationToken cancellationToken)
    {
        if (subjectId == Guid.Empty || scope.ScopeId == Guid.Empty)
        {
            return null;
        }

        try
        {
            return await _runner.ExecuteAsync<Membership?>(
                TenantScope.ForSubject(subjectId),
                async (connection, transaction, ct) =>
                {
                    await using var command = connection.Command(transaction, FindSql)
                        .AddParameter("p_subject_id", subjectId)
                        .AddParameter("p_scope_type", PostgresMapping.ToDatabaseValue(scope.Type))
                        .AddParameter("p_scope_id", scope.ScopeId);

                    await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
                    if (!await reader.ReadAsync(ct).ConfigureAwait(false))
                    {
                        return null;
                    }

                    return new Membership(
                        reader.GetGuid(0),
                        reader.GetGuid(1),
                        ResolveScope(reader.GetGuid(2), reader.GetGuid(3), reader.GetGuid(4)),
                        PostgresMapping.ToMembershipRole(reader.GetString(5)),
                        reader.GetBoolean(6));
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (NpgsqlException exception)
        {
            throw PostgresErrors.Unavailable("core.membership.find", exception);
        }
    }

    /// <summary>
    /// Exactly one scope column is set per row (constraint <c>membership_single_scope</c>). Si la fila no
    /// cumple ese contrato, se falla: no se elige un ámbito "más probable".
    /// </summary>
    private static MembershipScope ResolveScope(Guid customerAccountId, Guid tenantId, Guid organizationId)
    {
        var set = 0;
        var scope = default(MembershipScope);

        if (customerAccountId != Guid.Empty)
        {
            set++;
            scope = MembershipScope.ForCustomerAccount(customerAccountId);
        }

        if (tenantId != Guid.Empty)
        {
            set++;
            scope = MembershipScope.ForTenant(tenantId);
        }

        if (organizationId != Guid.Empty)
        {
            set++;
            scope = MembershipScope.ForOrganization(organizationId);
        }

        return set == 1
            ? scope
            : throw new InvalidOperationException(
                $"La membership leída tiene {set} columnas de ámbito informadas; el esquema exige exactamente una.");
    }
}
