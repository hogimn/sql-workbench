using System.Data;
using Oracle.ManagedDataAccess.Client;

namespace SqlWorkbench.DatabaseProviders.Oracle.QueryExecution.Queries;

public sealed class OracleResultCursor : IQueryCursor
{
    private readonly OracleDataReader reader;
    private readonly QueryCursorResources resources;

    public OracleResultCursor(OracleCommand command, OracleDataReader reader, Action<OracleResultCursor> released)
    {
        this.reader = reader;
        resources = new QueryCursorResources(command, reader, () => released(this));
    }

    public DataTable Schema => resources.Schema;
    public bool IsOpen => resources.IsOpen;

    public Task<QueryResult> ReadPageAsync(bool fetchAll, CancellationToken cancellationToken) =>
        OracleSession.FetchNextAsync(this, fetchAll, cancellationToken);

    public Task<QueryResult> ReadPageAsync(int rowsPerRoundTrip, CancellationToken cancellationToken)
        => QueryResultReader.ReadPageAsync(reader, Schema, this, OracleSession.RowLimit, cancellationToken,
            prepare: () => reader.RowsToFetchPerRoundTrip = rowsPerRoundTrip);

    public async Task ReadToEndAsync(DataTable results, CancellationToken cancellationToken)
    {
        await QueryResultReader.ReadRowsAsync(reader, results, int.MaxValue, cancellationToken);
    }

    internal Task<bool> ReadRowsForPlanAsync(DataTable results, int maxRows, CancellationToken cancellationToken) =>
        QueryResultReader.ReadRowsForPlanAsync(reader, results, maxRows, cancellationToken);

    public void Dispose() => resources.Dispose();
}
