using System.Collections;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace EnterpriseCore.Application.Tests.Testing;

/// <summary>
/// Conexión falsa que registra el orden de las operaciones. Permite verificar que el contexto de tenant se
/// fija con <c>SET LOCAL</c> dentro de una transacción, sin necesitar un PostgreSQL real.
/// </summary>
internal sealed class RecordingDbConnection : DbConnection
{
    private ConnectionState _state = ConnectionState.Closed;

    public List<string> Steps { get; } = [];

    public List<string> Commands { get; } = [];

    public List<bool> CommandHadTransaction { get; } = [];

    public bool Committed { get; private set; }

    public bool RolledBack { get; private set; }

    [AllowNull]
    public override string ConnectionString { get; set; } = string.Empty;

    public override string Database => "fake";

    public override string DataSource => "fake";

    public override string ServerVersion => "16";

    public override ConnectionState State => _state;

    public override void ChangeDatabase(string databaseName) => throw new NotSupportedException();

    public override void Close() => _state = ConnectionState.Closed;

    public override void Open() => _state = ConnectionState.Open;

    protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => Begin(isolationLevel);

    protected override ValueTask<DbTransaction> BeginDbTransactionAsync(
        IsolationLevel isolationLevel,
        CancellationToken cancellationToken = default) => ValueTask.FromResult(Begin(isolationLevel));

    protected override DbCommand CreateDbCommand() => new RecordingDbCommand(this);

    internal void Record(string commandText, bool hasTransaction)
    {
        Commands.Add(commandText);
        CommandHadTransaction.Add(hasTransaction);
    }

    internal void MarkCommitted()
    {
        Committed = true;
        Steps.Add("commit");
    }

    internal void MarkRolledBack()
    {
        RolledBack = true;
        Steps.Add("rollback");
    }

    private DbTransaction Begin(IsolationLevel isolationLevel)
    {
        Steps.Add("begin");
        return new RecordingDbTransaction(this, isolationLevel);
    }
}

internal sealed class RecordingDbTransaction : DbTransaction
{
    private readonly RecordingDbConnection _connection;

    public RecordingDbTransaction(RecordingDbConnection connection, IsolationLevel isolationLevel)
    {
        _connection = connection;
        IsolationLevel = isolationLevel;
    }

    public override IsolationLevel IsolationLevel { get; }

    protected override DbConnection DbConnection => _connection;

    public override void Commit() => _connection.MarkCommitted();

    public override void Rollback() => _connection.MarkRolledBack();

    public override Task CommitAsync(CancellationToken cancellationToken = default)
    {
        _connection.MarkCommitted();
        return Task.CompletedTask;
    }

    public override Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        _connection.MarkRolledBack();
        return Task.CompletedTask;
    }
}

internal sealed class RecordingDbCommand : DbCommand
{
    private readonly RecordingDbConnection _connection;
    private readonly RecordingDbParameterCollection _parameters = new();
    private DbTransaction? _transaction;

    public RecordingDbCommand(RecordingDbConnection connection) => _connection = connection;

    public override string CommandText { get; set; } = string.Empty;

    public override int CommandTimeout { get; set; } = 30;

    public override CommandType CommandType { get; set; } = CommandType.Text;

    public override bool DesignTimeVisible { get; set; }

    public override UpdateRowSource UpdatedRowSource { get; set; } = UpdateRowSource.None;

    protected override DbConnection DbConnection
    {
        get => _connection;
        set => throw new NotSupportedException();
    }

    protected override DbParameterCollection DbParameterCollection => _parameters;

    protected override DbTransaction? DbTransaction
    {
        get => _transaction;
        set => _transaction = value;
    }

    public override void Cancel()
    {
    }

    public override int ExecuteNonQuery() => Record();

    public override Task<int> ExecuteNonQueryAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Record());

    public override object? ExecuteScalar() => Record();

    public override void Prepare()
    {
    }

    protected override DbParameter CreateDbParameter() => new RecordingDbParameter();

    protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => throw new NotSupportedException();

    private int Record()
    {
        _connection.Record(CommandText, _transaction is not null);
        return 0;
    }
}

internal sealed class RecordingDbParameter : DbParameter
{
    public override DbType DbType { get; set; } = DbType.String;

    public override ParameterDirection Direction { get; set; } = ParameterDirection.Input;

    public override bool IsNullable { get; set; }

    [AllowNull]
    public override string ParameterName { get; set; } = string.Empty;

    public override int Size { get; set; }

    [AllowNull]
    public override string SourceColumn { get; set; } = string.Empty;

    public override bool SourceColumnNullMapping { get; set; }

    public override DataRowVersion SourceVersion { get; set; } = DataRowVersion.Current;

    [AllowNull]
    public override object? Value { get; set; }

    public override void ResetDbType() => DbType = DbType.String;
}

internal sealed class RecordingDbParameterCollection : DbParameterCollection
{
    public override int Count => 0;

    public override object SyncRoot => this;

    public override int Add(object value) => throw new NotSupportedException();

    public override void AddRange(Array values) => throw new NotSupportedException();

    public override void Clear() => throw new NotSupportedException();

    public override bool Contains(object value) => false;

    public override bool Contains(string value) => false;

    public override void CopyTo(Array array, int index) => throw new NotSupportedException();

    public override IEnumerator GetEnumerator() => Array.Empty<DbParameter>().GetEnumerator();

    public override int IndexOf(object value) => -1;

    public override int IndexOf(string parameterName) => -1;

    public override void Insert(int index, object value) => throw new NotSupportedException();

    public override void Remove(object value) => throw new NotSupportedException();

    public override void RemoveAt(int index) => throw new NotSupportedException();

    public override void RemoveAt(string parameterName) => throw new NotSupportedException();

    protected override DbParameter GetParameter(int index) => throw new NotSupportedException();

    protected override DbParameter GetParameter(string parameterName) => throw new NotSupportedException();

    protected override void SetParameter(int index, [AllowNull] DbParameter value) => throw new NotSupportedException();

    protected override void SetParameter(string parameterName, [AllowNull] DbParameter value) => throw new NotSupportedException();
}
