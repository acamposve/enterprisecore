using System.Diagnostics;
using Npgsql;

namespace EnterpriseCore.Migrator;

/// <summary>
/// Se lanza cuando otra ejecución tiene el advisory lock. No es un fallo de la migración: es una
/// condición de concurrencia que el operador debe resolver esperando.
/// </summary>
public sealed class MigrationLockUnavailableException : Exception
{
    public MigrationLockUnavailableException()
        : base("Otra ejecución del migrador mantiene el advisory lock; no se aplica ninguna migración.")
    {
    }
}

/// <summary>
/// Aplicador de migraciones: un advisory lock de sesión para excluir ejecuciones concurrentes, una
/// transacción por script y registro en <c>core.schema_migrations</c>.
/// </summary>
public sealed class SqlMigrationRunner
{
    private const long AdvisoryLockKey = 0x454E5453434F5245;

    private const string EnsureSchemaSql = "create schema if not exists core";

    private const string EnsureHistoryTableSql = """
        create table if not exists core.schema_migrations (
            migration_name text primary key,
            checksum text not null,
            applied_at timestamptz not null default now(),
            duration_ms integer not null
        );

        -- El esquema autorizado exige que todo objeto de core sea propiedad de core_migrator
        -- (verificación de estructura del dominio SQL). El ledger se crea aquí y se cede en el acto
        -- para no romper ese invariante. Solo se intenta si el rol existe y el ejecutor es miembro.
        do $$
        begin
            if exists (select 1 from pg_roles where rolname = 'core_migrator')
               and pg_has_role(current_user, 'core_migrator', 'MEMBER') then
                execute 'alter table core.schema_migrations owner to core_migrator';
            end if;
        end;
        $$;
        """;

    private const string ReadHistorySql = """
        select migration_name, checksum
        from core.schema_migrations
        """;

    private const string InsertHistorySql = """
        insert into core.schema_migrations (migration_name, checksum, duration_ms, applied_at)
        values (@p_migration_name, @p_checksum, @p_duration_ms, now())
        """;

    private readonly string _connectionString;
    private readonly Action<string> _log;

    public SqlMigrationRunner(string connectionString, Action<string>? log = null)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new ArgumentException("La cadena de conexión es obligatoria.", nameof(connectionString));
        }

        _connectionString = connectionString;
        _log = log ?? Console.WriteLine;
    }

    public async Task<int> RunAsync(IReadOnlyList<MigrationFile> migrations, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(migrations);

        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await AcquireLockAsync(connection, cancellationToken).ConfigureAwait(false);
        try
        {
            await ExecuteAsync(connection, transaction: null, EnsureSchemaSql, cancellationToken).ConfigureAwait(false);
            await ExecuteAsync(connection, transaction: null, EnsureHistoryTableSql, cancellationToken).ConfigureAwait(false);

            var applied = await ReadAppliedAsync(connection, cancellationToken).ConfigureAwait(false);
            var appliedCount = 0;

            foreach (var migration in migrations)
            {
                if (applied.TryGetValue(migration.Name, out var previousChecksum))
                {
                    if (!string.Equals(previousChecksum, migration.Checksum, StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException(
                            $"La migración '{migration.Name}' ya fue aplicada con otro contenido (checksum distinto). " +
                            "No se modifica un script ya aplicado: crea una migración nueva.");
                    }

                    _log($"omitida (ya aplicada): {migration.Name}");
                    continue;
                }

                await ApplyAsync(connection, migration, cancellationToken).ConfigureAwait(false);
                appliedCount++;
                _log($"aplicada: {migration.Name}");
            }

            return appliedCount;
        }
        finally
        {
            await ReleaseLockAsync(connection).ConfigureAwait(false);
        }
    }

    private async Task ApplyAsync(NpgsqlConnection connection, MigrationFile migration, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();

        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using (var script = new NpgsqlCommand(migration.Sql, connection, (NpgsqlTransaction)transaction))
            {
                script.CommandTimeout = 300;
                await script.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            stopwatch.Stop();

            await using (var history = new NpgsqlCommand(InsertHistorySql, connection, (NpgsqlTransaction)transaction))
            {
                history.Parameters.AddWithValue("p_migration_name", migration.Name);
                history.Parameters.AddWithValue("p_checksum", migration.Checksum);
                history.Parameters.AddWithValue(
                    "p_duration_ms",
                    (int)Math.Min(stopwatch.ElapsedMilliseconds, int.MaxValue));
                await history.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await TryRollbackAsync(transaction).ConfigureAwait(false);
            throw;
        }
    }

    private async Task<Dictionary<string, string>> ReadAppliedAsync(
        NpgsqlConnection connection,
        CancellationToken cancellationToken)
    {
        var applied = new Dictionary<string, string>(StringComparer.Ordinal);

        await using var command = new NpgsqlCommand(ReadHistorySql, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            applied[reader.GetString(0)] = reader.GetString(1);
        }

        return applied;
    }

    private static async Task ExecuteAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction? transaction,
        string sql,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task AcquireLockAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("select pg_try_advisory_lock(@p_key)", connection);
        command.Parameters.AddWithValue("p_key", AdvisoryLockKey);

        var acquired = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        if (acquired is not true)
        {
            throw new MigrationLockUnavailableException();
        }
    }

    private static async Task ReleaseLockAsync(NpgsqlConnection connection)
    {
        if (connection.State != System.Data.ConnectionState.Open)
        {
            return;
        }

        await using var command = new NpgsqlCommand("select pg_advisory_unlock(@p_key)", connection);
        command.Parameters.AddWithValue("p_key", AdvisoryLockKey);
        await command.ExecuteNonQueryAsync(CancellationToken.None).ConfigureAwait(false);
    }

    private static async Task TryRollbackAsync(System.Data.Common.DbTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            // La transacción ya no es utilizable; se propaga el error original.
        }
        catch (NpgsqlException)
        {
            // Igual que arriba: no se reemplaza la causa original.
        }
    }
}
