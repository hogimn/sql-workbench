using System.Data;

namespace SqlWorkbench.DatabaseProviders;

internal sealed class FixtureDatabaseProvider : IDatabaseProvider
{
    public string Id => "fixture";
    public string Name => "Fixture DB";
    public ConnectionFields ConnectionFields { get; } = new("9999", "Database");
    public IDatabaseMetadata Metadata => throw new NotSupportedException();

    public string DefaultSchema(DatabaseConnectionSettings settings) => "fixture";
    public string BuildConnectionString(DatabaseConnectionSettings settings, string password) => settings.Database;
    public Task TestConnectionAsync(string connectionString) => Task.CompletedTask;
    public IQuerySession CreateSession(string connectionString) => new FixtureSession();

    private sealed class FixtureSession : IQuerySession
    {
        public Task<QueryResult> ExecuteAsync(Contracts.SqlStatement statement, IReadOnlyList<QueryParameter> binds,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rows = new DataTable();
            rows.Columns.Add("answer", typeof(string));
            rows.Rows.Add(statement.Text);
            return Task.FromResult(new QueryResult(rows, false, null));
        }

        public void Dispose() { }
    }
}
