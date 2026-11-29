using System.Text.Json;
using EnterpriseCore.Application.Abstractions;
using EnterpriseCore.Application.Tenancy;
using EnterpriseCore.Infrastructure.Postgres.Data;
using EnterpriseCore.Infrastructure.Postgres.Tenancy;
using Npgsql;

namespace EnterpriseCore.Infrastructure.Postgres.Repositories;

/// <summary>
/// Registro de decisiones en el log append-only <c>core.audit_entry</c>. Cada decisión (permiso o
/// denegación) deja una fila en la misma transacción, con el motivo explícito dentro de <c>changes</c>.
/// </summary>
public sealed class NpgsqlDecisionAuditStore : IDecisionAuditStore
{
    private const string InsertSql = """
        insert into core.audit_entry (
            occurred_at,
            customer_account_id,
            tenant_id,
            organization_id,
            actor_subject_id,
            action,
            entity_type,
            entity_id,
            changes)
        values (
            @p_occurred_at,
            @p_customer_account_id,
            @p_tenant_id,
            @p_organization_id,
            @p_actor_subject_id,
            @p_action,
            @p_entity_type,
            @p_entity_id,
            @p_changes::jsonb)
        """;

    private const string DecisionAllowAction = "decision.allow";

    private const string DecisionDenyAction = "decision.deny";

    private const string CapabilityEntityType = "capability";

    private const string UnspecifiedEntityId = "unspecified";

    private readonly TenantScopeRunner _runner;

    public NpgsqlDecisionAuditStore(TenantScopeRunner runner)
    {
        ArgumentNullException.ThrowIfNull(runner);
        _runner = runner;
    }

    public async Task RecordAsync(DecisionAuditEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (entry.SubjectId == Guid.Empty || entry.CustomerAccountId == Guid.Empty || entry.TenantId == Guid.Empty)
        {
            // core.audit_entry exige cuenta y un actor concreto: una decisión sin ámbito no es
            // registrable y se rechaza explícitamente en vez de escribir una fila inútil.
            throw new ArgumentException(
                "La entrada de auditoría requiere sujeto, cuenta de cliente y tenant.",
                nameof(entry));
        }

        var scope = entry.OrganizationId is { } organizationId && organizationId != Guid.Empty
            ? TenantScope.ForOrganization(entry.SubjectId, entry.CustomerAccountId, entry.TenantId, organizationId)
            : TenantScope.ForTenant(entry.SubjectId, entry.CustomerAccountId, entry.TenantId);

        var changes = JsonSerializer.Serialize(new
        {
            allowed = entry.IsAllowed,
            reason = entry.Reason.ToString(),
            capability = entry.Capability,
            entitlementId = entry.EntitlementId,
            entitlementVersion = entry.EntitlementVersionValue,
            decidedAt = entry.DecidedAt,
        });

        try
        {
            await _runner.ExecuteAsync(
                scope,
                async (connection, transaction, ct) =>
                {
                    await using var command = connection.Command(transaction, InsertSql)
                        .AddParameter("p_occurred_at", entry.DecidedAt)
                        .AddParameter("p_customer_account_id", entry.CustomerAccountId)
                        .AddParameter("p_tenant_id", entry.TenantId)
                        .AddNullableUuid("p_organization_id", entry.OrganizationId)
                        .AddParameter("p_actor_subject_id", entry.SubjectId)
                        .AddParameter("p_action", entry.IsAllowed ? DecisionAllowAction : DecisionDenyAction)
                        .AddParameter("p_entity_type", CapabilityEntityType)
                        .AddParameter(
                            "p_entity_id",
                            string.IsNullOrWhiteSpace(entry.Capability) ? UnspecifiedEntityId : entry.Capability.Trim())
                        .AddParameter("p_changes", changes);

                    await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                    return true;
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (NpgsqlException exception)
        {
            throw PostgresErrors.Unavailable("core.audit_entry.insert", exception);
        }
    }
}
