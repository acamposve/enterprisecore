using System.Data.Common;
using Npgsql;
using NpgsqlTypes;

namespace EnterpriseCore.Infrastructure.Postgres.Data;

/// <summary>
/// Construcción de comandos Npgsql tipados. Los valores nulos se declaran con <see cref="NpgsqlDbType"/>
/// explícito: nunca se deja que el proveedor adivine el tipo de un parámetro DBNull.
/// </summary>
internal static class NpgsqlCommandExtensions
{
    public static NpgsqlCommand Command(this DbConnection connection, DbTransaction transaction, string commandText)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);

        if (connection is not NpgsqlConnection npgsqlConnection)
        {
            throw new InvalidOperationException("El ejecutor de ámbito requiere una conexión Npgsql.");
        }

        if (transaction is not NpgsqlTransaction npgsqlTransaction)
        {
            throw new InvalidOperationException("El ejecutor de ámbito requiere una transacción Npgsql.");
        }

        return new NpgsqlCommand(commandText, npgsqlConnection, npgsqlTransaction);
    }

    public static NpgsqlCommand AddParameter(this NpgsqlCommand command, string name, object value)
    {
        ArgumentNullException.ThrowIfNull(command);
        command.Parameters.AddWithValue(name, value);
        return command;
    }

    public static NpgsqlCommand AddNullableUuid(this NpgsqlCommand command, string name, Guid? value)
    {
        ArgumentNullException.ThrowIfNull(command);
        command.Parameters.Add(new NpgsqlParameter(name, NpgsqlDbType.Uuid) { Value = value ?? (object)DBNull.Value });
        return command;
    }

    public static NpgsqlCommand AddNullableInteger(this NpgsqlCommand command, string name, int? value)
    {
        ArgumentNullException.ThrowIfNull(command);
        command.Parameters.Add(new NpgsqlParameter(name, NpgsqlDbType.Integer) { Value = value ?? (object)DBNull.Value });
        return command;
    }
}
