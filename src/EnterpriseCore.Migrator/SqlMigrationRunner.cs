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
/// <para>
/// El ledger NO lo crea este proceso. Es DDL versionado
/// (<c>0011_core_migration_ledger.sql</c>) y pertenece a <c>core_migrator</c>, porque un ledger
/// creado aquí nacía antes de 0001 (el rol todavía no existía), quedaba con otro propietario y
/// recibía de 0008 una RLS sin política permisiva: el propio migrador no podía leer su historial y
/// la verificación estructural abortaba. Si la tabla no existe, este runner se detiene con un
/// mensaje accionable en lugar de improvisar el esquema.
/// </para>
/// </summary>
public sealed class SqlMigrationRunner
{
    private const long AdvisoryLockKey = 0x454E5453434F5245;

    private const string LedgerStatusSql = """
        select to_regclass('core.schema_migrations') is not null as ledger_exists,
               coalesce((select r.rolsuper from pg_roles r where r.rolname = current_user), false)
                 or exists (select 1
                            from pg_class c
                            where c.oid = to_regclass('core.schema_migrations')
                              and pg_get_userbyid(c.relowner) = current_user) as ledger_usable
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
            await EnsureLedgerAsync(connection, cancellationToken).ConfigureAwait(false);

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

    /// <summary>
    /// Comprueba que el ledger versionado existe y que esta sesión puede usarlo. No lo crea: crearlo
    /// aquí es lo que producía un propietario incorrecto y una RLS sin política permisiva (0011 lo
    /// explica).
    /// </summary>
    private static async Task EnsureLedgerAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(LedgerStatusSql, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        var exists = false;
        var usable = false;
        if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            exists = reader.GetBoolean(0);
            usable = reader.GetBoolean(1);
        }

        if (!exists)
        {
            throw new InvalidOperationException(
                "No existe core.schema_migrations. El historial de migraciones lo crea la migración " +
                "versionada 0011_core_migration_ledger.sql; el migrador ya no crea la tabla. Aplica " +
                "primero el conjunto versionado completo (0001..0011) con el bucle psql documentado " +
                "en database/README.md §2 y vuelve a ejecutar el migrador.");
        }

        if (!usable)
        {
            // La cuenta es más estrecha que la del error de existencia, y evita el peor modo de
            // fallo: con RLS activa y sin políticas, un rol que no sea el propietario ve CERO
            // filas en lugar de recibir un error, y el migrador reaplicaría todas las migraciones
            // creyendo que la base está vacía.
            throw new InvalidOperationException(
                "La conexión no es propietaria de core.schema_migrations ni superusuario. El ledger " +
                "tiene RLS activa y sin políticas, así que solo su propietario (core_migrator) puede " +
                "leerlo y escribirlo: con otro rol el historial se leería como vacío y se reaplicarían " +
                "todas las migraciones. Conecta como superusuario o ejecuta con " +
                "SET ROLE core_migrator (PGOPTIONS=\"-c role=core_migrator\").");
        }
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
