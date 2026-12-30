using System.Data;
using Microsoft.Data.SqlClient;
using SqlWorkbench.DatabaseProviders.QueryExecution.Connections;
using SqlWorkbench.DatabaseProviders.SqlServer.QueryExecution.Plans;

namespace SqlWorkbench.DatabaseProviders.SqlServer.QueryExecution.Queries;

public sealed class SqlServerSession : IQuerySession
{
    private readonly SqlConnection connection;
    private readonly HashSet<SqlServerResultCursor> cursors = [];
    private SqlTransaction? transaction;

    public SqlServerSession(string connectionString) : this(new SqlConnection(connectionString)) { }

    internal SqlServerSession(SqlConnection connection) => this.connection = connection;
    private bool commitOutcomeUnknown;

    public bool LastRollbackWasLocal { get; private set; }
    public bool HasChanges => transaction != null;
    public int PendingStatements { get; private set; }
    public long PendingAffectedRows { get; private set; }

    public Task<QueryResult> ExecuteAsync(SqlStatement statement, IReadOnlyList<QueryParameter> binds,
        CancellationToken cancellationToken) => ExecuteAsync(statement, binds, planRowLimit: null, cancellationToken);

    public Task<QueryResult> ExecuteWithPlanAsync(SqlStatement statement, IReadOnlyList<QueryParameter> binds,
        CancellationToken cancellationToken) => ExecuteWithPlanAsync(statement, binds, int.MaxValue, cancellationToken);

    public Task<QueryResult> ExecuteWithPlanAsync(SqlStatement statement, IReadOnlyList<QueryParameter> binds,
        int maxRows, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxRows);
        return ExecuteAsync(statement, binds, planRowLimit: maxRows, cancellationToken);
    }

    private async Task<QueryResult> ExecuteAsync(SqlStatement statement, IReadOnlyList<QueryParameter> binds,
        int? planRowLimit, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (statement.EndsTransaction)
        {
            await FinishAsync(statement.Operation == SqlOperation.Commit);
            return new QueryResult(null, false, null);
        }

        QuerySessionConnection.EnsurePendingTransactionIsReachable(connection, HasChanges, commitOutcomeUnknown);
        bool commitsImplicitly = statement.Operation is SqlOperation.AccessControl or SqlOperation.SchemaDefinition;
        if (commitsImplicitly && HasChanges)
        {
            throw new InvalidOperationException(statement.Operation == SqlOperation.AccessControl
                ? "Commit or roll back pending changes before changing permissions."
                : "Commit or roll back pending changes before running DDL.");
        }

        await QuerySessionConnection.OpenAsync(connection, HasChanges, cancellationToken);

        bool writesData = statement.Operation == SqlOperation.Write;
        if (writesData && transaction == null)
        {
            CloseCursors();
            transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        }

        var command = connection.CreateCommand();
        SqlDataReader? reader = null;
        try
        {
            command.Transaction = transaction;
            command.CommandText = statement.Text;
            foreach (var bind in binds)
            {
                var parameter = bind.Kind switch
                {
                    BindValueKind.Date => command.Parameters.Add(bind.Name, SqlDbType.DateTime2),
                    BindValueKind.Number => command.Parameters.Add(bind.Name, SqlDbType.Decimal),
                    _ => command.Parameters.Add(bind.Name, SqlDbType.NVarChar, -1)
                };
                parameter.Value = bind.Value;
            }

            if (commitsImplicitly)
            {
                using (command)
                {
                    await command.ExecuteNonQueryAsync(cancellationToken);
                }
                return new QueryResult(null, false, null);
            }

            if (planRowLimit is int maxRows)
            {
                using (command)
                {
                    try
                    {
                        return await SqlServerExecutionPlans.ReadActualAsync(command, maxRows, cancellationToken);
                    }
                    finally
                    {
                        if (connection.State == ConnectionState.Open)
                        {
                            using var reset = connection.CreateCommand();
                            reset.Transaction = transaction;
                            reset.CommandText = "SET STATISTICS XML OFF;";
                            await reset.ExecuteNonQueryAsync(CancellationToken.None);
                        }
                    }
                }
            }

            reader = await command.ExecuteReaderAsync(cancellationToken);
            if (writesData)
            {
                PendingStatements++;
            }
            if (reader.FieldCount == 0)
            {
                await reader.DisposeAsync();
                int affected = reader.RecordsAffected;
                RecordAffectedRows(writesData, affected);
                command.Dispose();
                return new QueryResult(null, false, affected >= 0 ? affected : null);
            }

            var cursor = new SqlServerResultCursor(command, reader, (item, affected) =>
            {
                cursors.Remove(item);
                RecordAffectedRows(writesData, affected);
            });
            cursors.Add(cursor);
            reader = null;
            return await cursor.ReadPageAsync(fetchAll: false, cancellationToken);
        }
        catch
        {
            reader?.Dispose();
            command.Dispose();
            throw;
        }
    }

    public async Task FinishAsync(bool commit)
    {
        LastRollbackWasLocal = false;
        if (transaction == null)
        {
            return;
        }

        bool canFinishOnServer = QuerySessionConnection.CanFinishOnServer(connection, commit, commitOutcomeUnknown);
        CloseCursors();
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
        ResetTransaction();
        LastRollbackWasLocal = !canFinishOnServer;
        commitOutcomeUnknown = false;
    }

    public void Dispose()
    {
        try
        {
            CloseCursors();
        }
        finally
        {
            ResetTransaction();
            connection.Dispose();
        }
    }

    private void CloseCursors()
    {
        foreach (var cursor in cursors.ToArray())
        {
            cursor.Dispose();
        }
    }

    private void ResetTransaction()
    {
        transaction?.Dispose();
        transaction = null;
        PendingStatements = 0;
        PendingAffectedRows = 0;
    }

    private void RecordAffectedRows(bool writesData, int affected)
    {
        if (writesData && affected > 0)
        {
            PendingAffectedRows += affected;
        }
    }
}
