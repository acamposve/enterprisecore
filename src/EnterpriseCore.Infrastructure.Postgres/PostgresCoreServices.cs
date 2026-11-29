using System.Data.Common;
using EnterpriseCore.Application.Abstractions;
using EnterpriseCore.Infrastructure.Postgres.Repositories;
using EnterpriseCore.Infrastructure.Postgres.Tenancy;
using Npgsql;

namespace EnterpriseCore.Infrastructure.Postgres;

/// <summary>
/// Punto de composición de la infraestructura Postgres: un único <see cref="NpgsqlDataSource"/> (pool de
/// conexiones reutilizable de forma segura con PgBouncer) y los repositorios sobre él.
/// </summary>
public sealed class PostgresCoreServices : IAsyncDisposable
{
    private readonly NpgsqlDataSource _dataSource;

    public PostgresCoreServices(string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new ArgumentException("La cadena de conexión del Core es obligatoria.", nameof(connectionString));
        }

        _dataSource = new NpgsqlDataSourceBuilder(connectionString).Build();

        ScopeRunner = new TenantScopeRunner(OpenConnectionAsync);
        Subjects = new NpgsqlSubjectStore(ScopeRunner);
        TenantDirectory = new NpgsqlTenantDirectory(ScopeRunner);
        Entitlements = new NpgsqlEntitlementStore(ScopeRunner);
        Memberships = new NpgsqlMembershipStore(ScopeRunner);
        DecisionAudits = new NpgsqlDecisionAuditStore(ScopeRunner);
    }

    public TenantScopeRunner ScopeRunner { get; }

    public ISubjectStore Subjects { get; }

    public ITenantDirectory TenantDirectory { get; }

    public IEntitlementStore Entitlements { get; }

    public IMembershipStore Memberships { get; }

    public IDecisionAuditStore DecisionAudits { get; }

    public ValueTask DisposeAsync() => _dataSource.DisposeAsync();

    private async Task<DbConnection> OpenConnectionAsync(CancellationToken cancellationToken) =>
        await _dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
}
