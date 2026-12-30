using System.Data;
using Oracle.ManagedDataAccess.Client;
using SqlWorkbench.DatabaseProviders.QueryExecution.Connections;
using SqlWorkbench.DatabaseProviders.QueryExecution.Plans;
using SqlWorkbench.DatabaseProviders.Oracle.QueryExecution.Plans;

namespace SqlWorkbench.DatabaseProviders.Oracle.QueryExecution.Queries;

public sealed class OracleSession : IQuerySession
{
    public const int RowLimit = QueryResult.PageSize;
    private const int PageFetchBatchSize = 50;
    internal const int PageRowsPerRoundTrip = PageFetchBatchSize - 1;
    public const int FullFetchRowsPerRoundTrip = RowLimit - 1;
    private readonly HashSet<OracleResultCursor> cursors = [];
    private readonly OracleConnection connection;
    private OracleTransaction? transaction;

    public OracleSession(string connectionString) : this(new OracleConnection(connectionString)) { }

    internal OracleSession(OracleConnection connection) => this.connection = connection;
    private bool commitOutcomeUnknown;

    public bool LastRollbackWasLocal { get; private set; }
    public bool HasChanges => transaction != null;
    public int PendingStatements { get; private set; }
    public long PendingAffectedRows { get; private set; }

    public Task<ExecutionPlan> ReadActualPlanAsync(string marker, CancellationToken cancellationToken) =>
        OracleExecutionPlans.ReadCursorAsync(connection, transaction, marker, cancellationToken);

    public Task<QueryResult> ExecuteWithPlanAsync(SqlStatement statement, IReadOnlyList<QueryParameter> binds,
        CancellationToken cancellationToken) => ExecuteWithPlanAsync(statement, binds, int.MaxValue, cancellationToken);

    public async Task<QueryResult> ExecuteWithPlanAsync(SqlStatement statement, IReadOnlyList<QueryParameter> binds,
        int maxRows, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxRows);
        string marker = $"/* Workbench plan {Guid.NewGuid():N} */";
        string sql = OraclePlanStatistics.AddHint(statement.Text, marker);
        var result = await FetchCompleteResultAsync(sql, binds, maxRows, cancellationToken);
        try
        {
            return result with { Plan = await ReadActualPlanAsync(marker, cancellationToken) };
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested)
        {
            return result with
            {
                PlanFeedback = OracleExecutionPlans.IsMissingReadAccess(error)
                    ? "Actual plan unavailable. This Oracle account needs read access to the execution plan views."
                    : $"Could not read execution statistics. {error.Message}"
            };
        }
        catch
        {
            result.Rows?.Dispose();
            throw;
        }
    }

    public async Task<QueryResult> ExecuteAsync(SqlStatement statement, IReadOnlyList<QueryParameter> binds,
        CancellationToken cancellationToken)
    {
        if (statement.EndsTransaction)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await FinishAsync(statement.Operation == SqlOperation.Commit);
            return new QueryResult(null, false, null);
        }
        if (statement.Operation == SqlOperation.Read)
        {
            var cursor = await OpenCursorAsync(statement.Text, binds, PageRowsPerRoundTrip, cancellationToken);
            return await cursor.ReadPageAsync(PageRowsPerRoundTrip, cancellationToken);
        }

        QuerySessionConnection.EnsurePendingTransactionIsReachable(connection, HasChanges, commitOutcomeUnknown);
        bool commitsImplicitly = statement.Operation is SqlOperation.AccessControl or SqlOperation.SchemaDefinition;
        if (commitsImplicitly)
        {
            if (HasChanges)
            {
                throw new InvalidOperationException(statement.Operation == SqlOperation.AccessControl
                    ? "Commit or roll back pending changes before running GRANT or REVOKE."
                    : "Commit or roll back pending changes before running DDL.");
            }

            await OpenAsync(cancellationToken);
            using var definitionCommand = CreateCommand(statement.Text, binds);
            await definitionCommand.ExecuteNonQueryAsync(cancellationToken);
            return new QueryResult(null, false, null);
        }

        await OpenAsync(cancellationToken);
        transaction ??= (OracleTransaction)await connection.BeginTransactionAsync(cancellationToken);
        using var command = CreateCommand(statement.Text, binds);
        int affected = await command.ExecuteNonQueryAsync(cancellationToken);
        PendingStatements++;
        if (affected > 0)
        {
            PendingAffectedRows += affected;
        }
        return new QueryResult(null, false, affected);
    }

    public static Task<QueryResult> FetchNextAsync(OracleResultCursor cursor, bool fetchAll, CancellationToken cancellationToken) =>
        cursor.ReadPageAsync(fetchAll ? FullFetchRowsPerRoundTrip : PageRowsPerRoundTrip, cancellationToken);

    public Task<QueryResult> FetchCompleteResultAsync(string sql, IReadOnlyList<QueryParameter> binds,
        CancellationToken cancellationToken) => FetchCompleteResultAsync(sql, binds, int.MaxValue, cancellationToken);

    private async Task<QueryResult> FetchCompleteResultAsync(string sql, IReadOnlyList<QueryParameter> binds,
        int maxRows, CancellationToken cancellationToken)
    {
        using var cursor = await OpenCursorAsync(sql, binds, FullFetchRowsPerRoundTrip, cancellationToken);
        var results = cursor.Schema.Clone();
        try
        {
            results.BeginLoadData();
            bool truncated = await cursor.ReadRowsForPlanAsync(results, maxRows, cancellationToken);
            results.EndLoadData();
            return new QueryResult(results, truncated, null);
        }
        catch
        {
            results.Dispose();
            throw;
        }
    }

    private async Task<OracleResultCursor> OpenCursorAsync(string sql, IReadOnlyList<QueryParameter> binds, int rowsPerRoundTrip,
        CancellationToken cancellationToken)
    {
        await OpenAsync(cancellationToken);
        var command = CreateCommand(sql, binds);
        OracleDataReader? reader = null;
        try
        {
            command.RowsToFetchPerRoundTrip = rowsPerRoundTrip;
            reader = await command.ExecuteReaderAsync(cancellationToken);
            var cursor = new OracleResultCursor(command, reader, item => cursors.Remove(item));
            cursors.Add(cursor);
            return cursor;
        }
        catch
        {
            reader?.Dispose();
            command.Dispose();
            throw;
        }
    }

    private Task OpenAsync(CancellationToken cancellationToken)
    {
        QuerySessionConnection.EnsurePendingTransactionIsReachable(connection, HasChanges, commitOutcomeUnknown);
        return QuerySessionConnection.OpenAsync(connection, HasChanges, cancellationToken);
    }

    private OracleCommand CreateCommand(string sql, IReadOnlyList<QueryParameter> binds)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = transaction;
        command.BindByName = true;
        foreach (var bind in binds)
        {
            OracleDbType type = bind.Kind switch
            {
                BindValueKind.Number => OracleDbType.Decimal,
                BindValueKind.Date => OracleDbType.Date,
                _ => OracleDbType.Varchar2
            };
            command.Parameters.Add(bind.Name, type).Value = bind.Value;
        }
        return command;
    }

    public async Task FinishAsync(bool commit)
    {
        LastRollbackWasLocal = false;
        if (transaction == null)
        {
            return;
        }
        bool canFinishOnServer = QuerySessionConnection.CanFinishOnServer(connection, commit, commitOutcomeUnknown);
        foreach (var cursor in cursors.ToArray())
        {
            cursor.Dispose();
        }
        if (commitOutcomeUnknown)
        {
            await connection.CloseAsync();
        }
        if (canFinishOnServer && commit)
        {
            try
            {
                await QuerySessionConnection.CommitAsync(connection, transaction);
            }
            catch (CommitOutcomeUnknownException)
            {
                commitOutcomeUnknown = true;
                throw;
            }
        }
        else if (canFinishOnServer)
        {
            await transaction.RollbackAsync();
        }
        transaction.Dispose();
        transaction = null;
        PendingStatements = 0;
        PendingAffectedRows = 0;
        LastRollbackWasLocal = !canFinishOnServer;
        commitOutcomeUnknown = false;
    }

    public void Dispose()
    {
        foreach (var cursor in cursors.ToArray())
        {
            cursor.Dispose();
        }
        transaction?.Dispose();
        connection.Dispose();
    }

}
