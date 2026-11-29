using EnterpriseCore.Application.Abstractions;
using EnterpriseCore.Application.Tenancy;
using EnterpriseCore.Domain.Identities;
using EnterpriseCore.Infrastructure.Postgres.Data;
using EnterpriseCore.Infrastructure.Postgres.Tenancy;
using Npgsql;

namespace EnterpriseCore.Infrastructure.Postgres.Repositories;

/// <summary>
/// Lectura del espejo de identidad (<c>core.identity_subject</c>). No se guardan ni se leen
/// credenciales: solo el reflejo del sujeto OIDC.
/// La política de la tabla permite leer el propio sujeto (<c>id = core.current_subject_id()</c>), por eso
/// el ámbito es de sujeto y no necesita cuenta ni tenant.
/// </summary>
public sealed class NpgsqlSubjectStore : ISubjectStore
{
    private const string FindSql = """
        select id, email, display_name, is_active
        from core.identity_subject
        where id = @p_subject_id
        """;

    private readonly TenantScopeRunner _runner;

    public NpgsqlSubjectStore(TenantScopeRunner runner)
    {
        ArgumentNullException.ThrowIfNull(runner);
        _runner = runner;
    }

    public async Task<Subject?> FindAsync(Guid subjectId, CancellationToken cancellationToken)
    {
        if (subjectId == Guid.Empty)
        {
            return null;
        }

        try
        {
            return await _runner.ExecuteAsync<Subject?>(
                TenantScope.ForSubject(subjectId),
                async (connection, transaction, ct) =>
                {
                    await using var command = connection.Command(transaction, FindSql)
                        .AddParameter("p_subject_id", subjectId);

                    await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
                    if (!await reader.ReadAsync(ct).ConfigureAwait(false))
                    {
                        return null;
                    }

                    return new Subject(
                        reader.GetGuid(0),
                        reader.IsDBNull(1) ? null : reader.GetString(1),
                        reader.IsDBNull(2) ? null : reader.GetString(2),
                        PostgresMapping.ToSubjectStatus(reader.GetBoolean(3)));
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (NpgsqlException exception)
        {
            throw PostgresErrors.Unavailable("core.identity_subject.find", exception);
        }
    }
}
