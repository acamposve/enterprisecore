using EnterpriseCore.Application.Abstractions;
using EnterpriseCore.Application.Tenancy;
using EnterpriseCore.Domain.Entitlements;
using EnterpriseCore.Infrastructure.Postgres.Data;
using EnterpriseCore.Infrastructure.Postgres.Tenancy;
using Npgsql;

namespace EnterpriseCore.Infrastructure.Postgres.Repositories;

/// <summary>
/// Almacén de entitlements sobre <c>core.entitlement</c>. La versión la incrementa el trigger
/// <c>core.bump_version()</c> en cada UPDATE, así que es la fuente de invalidación de caché.
/// La revocación es un UPDATE condicionado a <c>revoked_at is null</c>: idempotente y sin reactivar nada.
/// </summary>
public sealed class NpgsqlEntitlementStore : IEntitlementStore
{
    private const string FindForFeatureSql = """
        select e.id,
               e.customer_account_id,
               e.tenant_id,
               e.feature_key,
               e.effective_from,
               e.effective_until,
               e.revoked_at,
               e.revoked_by,
               e.revocation_reason,
               e.version
        from core.entitlement e
        where e.customer_account_id = @p_customer_account_id
          and e.feature_key = @p_feature_key
          and (e.tenant_id is null or e.tenant_id = @p_tenant_id)
        order by (e.revoked_at is null) desc,
                 (e.tenant_id is not null) desc,
                 e.effective_from desc,
                 e.id
        limit 1
        """;

    private const string GetVersionSql = """
        select version
        from core.entitlement
        where id = @p_entitlement_id
        """;

    private const string RevokeSql = """
        update core.entitlement
           set revoked_at = @p_revoked_at,
               revoked_by = @p_revoked_by,
               revocation_reason = @p_revocation_reason
         where id = @p_entitlement_id
           and revoked_at is null
        returning version
        """;

    private const string CurrentStateSql = """
        select version, revoked_at
        from core.entitlement
        where id = @p_entitlement_id
        """;

    private readonly TenantScopeRunner _runner;

    public NpgsqlEntitlementStore(TenantScopeRunner runner)
    {
        ArgumentNullException.ThrowIfNull(runner);
        _runner = runner;
    }

    public async Task<Entitlement?> FindForCapabilityAsync(
        TenantScope scope,
        Guid customerAccountId,
        Guid tenantId,
        string capability,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);

        if (customerAccountId == Guid.Empty || tenantId == Guid.Empty || string.IsNullOrWhiteSpace(capability))
        {
            return null;
        }

        try
        {
            return await _runner.ExecuteAsync<Entitlement?>(
                scope,
                async (connection, transaction, ct) =>
                {
                    await using var command = connection.Command(transaction, FindForFeatureSql)
                        .AddParameter("p_customer_account_id", customerAccountId)
                        .AddParameter("p_tenant_id", tenantId)
                        .AddParameter("p_feature_key", capability.Trim());

                    await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
                    if (!await reader.ReadAsync(ct).ConfigureAwait(false))
                    {
                        return null;
                    }

                    return ReadEntitlement(reader);
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (NpgsqlException exception)
        {
            throw PostgresErrors.Unavailable("core.entitlement.find_for_feature", exception);
        }
    }

    public async Task<EntitlementVersion?> GetVersionAsync(
        TenantScope scope,
        Guid entitlementId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);

        if (entitlementId == Guid.Empty)
        {
            return null;
        }

        try
        {
            return await _runner.ExecuteAsync<EntitlementVersion?>(
                scope,
                async (connection, transaction, ct) =>
                {
                    await using var command = connection.Command(transaction, GetVersionSql)
                        .AddParameter("p_entitlement_id", entitlementId);

                    var scalar = await command.ExecuteScalarAsync(ct).ConfigureAwait(false);
                    return scalar is long version ? PostgresMapping.ToEntitlementVersion(version) : null;
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (NpgsqlException exception)
        {
            throw PostgresErrors.Unavailable("core.entitlement.get_version", exception);
        }
    }

    public async Task<RevocationWriteResult> RevokeAsync(
        TenantScope scope,
        Guid entitlementId,
        Guid actorSubjectId,
        RevocationReason reason,
        DateTimeOffset revokedAt,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);

        if (entitlementId == Guid.Empty)
        {
            throw new ArgumentException("El entitlement es obligatorio.", nameof(entitlementId));
        }

        if (actorSubjectId == Guid.Empty)
        {
            throw new ArgumentException("El sujeto que revoca es obligatorio.", nameof(actorSubjectId));
        }

        try
        {
            return await _runner.ExecuteAsync(
                scope,
                async (connection, transaction, ct) =>
                {
                    await using (var update = connection.Command(transaction, RevokeSql)
                        .AddParameter("p_revoked_at", revokedAt)
                        .AddParameter("p_revoked_by", actorSubjectId)
                        .AddParameter("p_revocation_reason", PostgresMapping.ToDatabaseValue(reason))
                        .AddParameter("p_entitlement_id", entitlementId))
                    {
                        var scalar = await update.ExecuteScalarAsync(ct).ConfigureAwait(false);
                        if (scalar is long revokedVersion)
                        {
                            return RevocationWriteResult.RevokedNow(PostgresMapping.ToEntitlementVersion(revokedVersion));
                        }
                    }

                    await using var current = connection.Command(transaction, CurrentStateSql)
                        .AddParameter("p_entitlement_id", entitlementId);

                    await using var reader = await current.ExecuteReaderAsync(ct).ConfigureAwait(false);
                    if (!await reader.ReadAsync(ct).ConfigureAwait(false))
                    {
                        return RevocationWriteResult.NotFound();
                    }

                    var version = PostgresMapping.ToEntitlementVersion(reader.GetInt64(0));
                    if (!reader.IsDBNull(1))
                    {
                        return RevocationWriteResult.AlreadyRevokedResult(version);
                    }

                    // La sentencia de UPDATE no revocó una fila no revocada: solo puede ser que el
                    // entitlement esté fuera del ámbito visible del rol de ejecución.
                    return RevocationWriteResult.NotFound();
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (NpgsqlException exception)
        {
            throw PostgresErrors.Unavailable("core.entitlement.revoke", exception);
        }
    }

    private static Entitlement ReadEntitlement(NpgsqlDataReader reader)
    {
        RevocationReason? revocationReason = reader.IsDBNull(8)
            ? null
            : PostgresMapping.ToRevocationReason(reader.GetString(8));

        return new Entitlement(
            reader.GetGuid(0),
            reader.GetGuid(1),
            tenantId: reader.IsDBNull(2) ? null : reader.GetGuid(2),
            featureKey: reader.GetString(3),
            effectiveFrom: reader.GetFieldValue<DateTimeOffset>(4),
            effectiveUntil: reader.IsDBNull(5) ? null : reader.GetFieldValue<DateTimeOffset>(5),
            version: PostgresMapping.ToEntitlementVersion(reader.GetInt64(9)),
            revokedAt: reader.IsDBNull(6) ? null : reader.GetFieldValue<DateTimeOffset>(6),
            revokedBy: reader.IsDBNull(7) ? null : reader.GetGuid(7),
            revocationReason: revocationReason);
    }
}
