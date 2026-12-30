using Microsoft.Data.SqlClient;

namespace SqlWorkbench.DatabaseProviders.SqlServer.QueryExecution.Queries;

internal sealed class SqlServerResultCursor : IQueryCursor
{
    private readonly SqlCommand command;
    private readonly SqlDataReader reader;
    private readonly QueryCursorResources resources;

    public SqlServerResultCursor(SqlCommand command, SqlDataReader reader, Action<SqlServerResultCursor, int> released)
    {
        this.command = command;
        this.reader = reader;
        resources = new QueryCursorResources(command, reader, () => released(this, reader.RecordsAffected));
    }

    public bool IsOpen => resources.IsOpen;

    public Task<QueryResult> ReadPageAsync(bool fetchAll, CancellationToken cancellationToken) =>
        QueryResultReader.ReadPageAsync(reader, resources.Schema, this, QueryResult.PageSize, cancellationToken, command.Cancel);

    public void Cancel()
    {
        if (!IsOpen)
        {
            return;
        }
        try
        {
            command.Cancel();
        }
        finally
        {
            Dispose();
        }
    }

    public void Dispose() => resources.Dispose();
}
