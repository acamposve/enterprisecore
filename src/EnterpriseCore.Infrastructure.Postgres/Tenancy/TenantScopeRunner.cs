using System.Data.Common;
using EnterpriseCore.Application.Tenancy;

namespace EnterpriseCore.Infrastructure.Postgres.Tenancy;

/// <summary>
/// Ejecuta trabajo contra la base dentro de una transacción explícita que fija el contexto de ámbito
/// (<c>request.jwt.claims</c> con <c>is_local = true</c>, el equivalente parametrizable de <c>SET LOCAL</c>)
/// antes de cualquier sentencia de negocio, y lo descarta al confirmar o revertir.
/// </summary>
public sealed class TenantScopeRunner
{
    private readonly Func<CancellationToken, Task<DbConnection>> _openConnection;

    public TenantScopeRunner(Func<CancellationToken, Task<DbConnection>> openConnection)
    {
        ArgumentNullException.ThrowIfNull(openConnection);
        _openConnection = openConnection;
    }

    /// <summary>
    /// Abre conexión, inicia transacción, aplica <c>SET LOCAL</c> de cada parámetro requerido, ejecuta el
    /// trabajo y confirma. Si el trabajo falla, revierte antes de propagar el error.
    /// </summary>
    public async Task<T> ExecuteAsync<T>(
        TenantScope scope,
        Func<DbConnection, DbTransaction, CancellationToken, Task<T>> work,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(work);

        var commands = TenantScopeSql.BuildCommands(scope);

        await using var connection = await _openConnection(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            foreach (var statement in commands)
            {
                await using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = statement;
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            var result = await work(connection, transaction, cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return result;
        }
        catch
        {
            await TryRollbackAsync(transaction).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// El rollback se intenta sin sustituir la excepción original: un fallo aquí no debe ocultar la causa
    /// real, que es la que se informa al llamador.
    /// </summary>
    private static async Task TryRollbackAsync(DbTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            // La conexión ya no es utilizable; el error original es el que se propaga.
        }
        catch (DbException)
        {
            // Igual que el caso anterior: el rollback fallido no reemplaza la causa original.
        }
    }
}
