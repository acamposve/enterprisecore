using EnterpriseCore.Application.Abstractions;
using EnterpriseCore.Application.Tenancy;
using EnterpriseCore.Domain.Tenants;
using EnterpriseCore.Infrastructure.Postgres.Data;
using EnterpriseCore.Infrastructure.Postgres.Tenancy;
using Npgsql;

namespace EnterpriseCore.Infrastructure.Postgres.Repositories;

/// <summary>
/// Directorio de tenants y organizaciones del esquema autorizado (<c>core.tenant</c>,
/// <c>core.organization</c>). Toda consulta con ámbito viaja en una transacción con
/// <c>request.jwt.claims</c> fijado localmente, de modo que las políticas RLS filtran por cuenta y tenant.
/// </summary>
public sealed class NpgsqlTenantDirectory : ITenantDirectory
{
    private const string FindTenantSql = """
        select id, customer_account_id, display_name, state
        from core.tenant
        where id = @p_tenant_id
        """;

    private const string FindOrganizationSql = """
        select id, tenant_id, display_name, state
        from core.organization
        where id = @p_organization_id
        """;

    private const string ListAccountTenantsSql = """
        select id, customer_account_id, display_name
        from core.tenant
        where customer_account_id = @p_customer_account_id
          and state = 'Active'
        order by display_name, id
        """;

    private const string ListTenantFeaturesSql = """
        select e.feature_key, e.version
        from core.entitlement e
        where e.customer_account_id = @p_customer_account_id
          and (e.tenant_id is null or e.tenant_id = @p_tenant_id)
          and e.revoked_at is null
          and e.effective_from <= now()
          and (e.effective_until is null or e.effective_until > now())
        order by e.feature_key
        """;

    private readonly TenantScopeRunner _runner;

    public NpgsqlTenantDirectory(TenantScopeRunner runner)
    {
        ArgumentNullException.ThrowIfNull(runner);
        _runner = runner;
    }

    public async Task<Tenant?> FindTenantAsync(TenantScope scope, Guid tenantId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);

        if (tenantId == Guid.Empty)
        {
            return null;
        }

        try
        {
            return await _runner.ExecuteAsync<Tenant?>(
                scope,
                async (connection, transaction, ct) =>
                {
                    await using var command = connection.Command(transaction, FindTenantSql)
                        .AddParameter("p_tenant_id", tenantId);

                    await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
                    if (!await reader.ReadAsync(ct).ConfigureAwait(false))
                    {
                        return null;
                    }

                    return new Tenant(
                        reader.GetGuid(0),
                        reader.GetGuid(1),
                        reader.GetString(2),
                        PostgresMapping.ToLifecycleStatus(reader.GetString(3)),
                        createdAt: default);
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (NpgsqlException exception)
        {
            throw PostgresErrors.Unavailable("core.tenant.find", exception);
        }
    }

    public async Task<Organization?> FindOrganizationAsync(TenantScope scope, Guid organizationId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);

        if (organizationId == Guid.Empty)
        {
            return null;
        }

        try
        {
            return await _runner.ExecuteAsync<Organization?>(
                scope,
                async (connection, transaction, ct) =>
                {
                    await using var command = connection.Command(transaction, FindOrganizationSql)
                        .AddParameter("p_organization_id", organizationId);

                    await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
                    if (!await reader.ReadAsync(ct).ConfigureAwait(false))
                    {
                        return null;
                    }

                    return new Organization(
                        reader.GetGuid(0),
                        reader.GetGuid(1),
                        reader.GetString(2),
                        // El esquema autorizado no distingue empresa de sucursal: no se inventa el dato.
                        kind: null,
                        PostgresMapping.ToLifecycleStatus(reader.GetString(3)),
                        createdAt: default);
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (NpgsqlException exception)
        {
            throw PostgresErrors.Unavailable("core.organization.find", exception);
        }
    }

    /// <summary>
    /// Dos pasos porque las políticas RLS son por ámbito: con el contexto de cuenta se listan los tenants
    /// cubiertos por la membership del sujeto y, con el contexto de cada tenant, las claves de producto
    /// vigentes (incluidas las concesiones de cuenta completa). El coste es una consulta por tenant.
    /// </summary>
    public async Task<IReadOnlyList<VisibleTenant>> ListVisibleTenantsAsync(
        TenantScope scope,
        Guid customerAccountId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);

        if (customerAccountId == Guid.Empty || scope.SubjectId == Guid.Empty)
        {
            return [];
        }

        var tenants = await ListAccountTenantsAsync(scope, customerAccountId, cancellationToken).ConfigureAwait(false);
        if (tenants.Count == 0)
        {
            return [];
        }

        var visible = new List<VisibleTenant>(tenants.Count);
        foreach (var tenant in tenants)
        {
            var tenantScope = TenantScope.ForTenant(scope.SubjectId, customerAccountId, tenant.TenantId);
            var features = await ListActiveFeaturesAsync(tenantScope, customerAccountId, tenant.TenantId, cancellationToken)
                .ConfigureAwait(false);

            visible.Add(new VisibleTenant(
                tenant.CustomerAccountId,
                tenant.TenantId,
                tenant.Name,
                features.MaxFeatureVersion,
                features.FeatureKeys));
        }

        return visible;
    }

    private async Task<List<(Guid TenantId, Guid CustomerAccountId, string Name)>> ListAccountTenantsAsync(
        TenantScope scope,
        Guid customerAccountId,
        CancellationToken cancellationToken)
    {
        try
        {
            return await _runner.ExecuteAsync(
                scope,
                async (connection, transaction, ct) =>
                {
                    await using var command = connection.Command(transaction, ListAccountTenantsSql)
                        .AddParameter("p_customer_account_id", customerAccountId);

                    await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);

                    var rows = new List<(Guid, Guid, string)>();
                    while (await reader.ReadAsync(ct).ConfigureAwait(false))
                    {
                        rows.Add((reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2)));
                    }

                    return rows;
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (NpgsqlException exception)
        {
            throw PostgresErrors.Unavailable("core.tenant.list_for_account", exception);
        }
    }

    private async Task<(IReadOnlyList<string> FeatureKeys, int MaxFeatureVersion)> ListActiveFeaturesAsync(
        TenantScope scope,
        Guid customerAccountId,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        try
        {
            return await _runner.ExecuteAsync(
                scope,
                async (connection, transaction, ct) =>
                {
                    await using var command = connection.Command(transaction, ListTenantFeaturesSql)
                        .AddParameter("p_customer_account_id", customerAccountId)
                        .AddParameter("p_tenant_id", tenantId);

                    await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);

                    var features = new List<string>();
                    var maxVersion = 0;
                    while (await reader.ReadAsync(ct).ConfigureAwait(false))
                    {
                        features.Add(reader.GetString(0));
                        var version = reader.GetInt64(1);
                        if (version > maxVersion && version <= int.MaxValue)
                        {
                            maxVersion = (int)version;
                        }
                    }

                    return ((IReadOnlyList<string>)features, maxVersion);
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (NpgsqlException exception)
        {
            throw PostgresErrors.Unavailable("core.entitlement.list_for_tenant", exception);
        }
    }
}
