using SqlWorkbench.DatabaseProviders.QueryExecution.Plans;
using SqlWorkbench.DatabaseProviders.SqlServer.QueryExecution.Connections;
using SqlWorkbench.DatabaseProviders.SqlServer.QueryExecution.Metadata;
using SqlWorkbench.DatabaseProviders.SqlServer.QueryExecution.Plans;
using SqlWorkbench.DatabaseProviders.SqlServer.QueryExecution.Queries;

namespace SqlWorkbench.DatabaseProviders;

internal sealed class SqlServerDatabaseProvider : IDatabaseProvider
{
    private readonly SqlServerMetadata metadata = new();

    public string Id => BuiltInDatabaseIds.SqlServer;
    public string Name => "SQL Server";
    public bool IsDefault => false;
    public ConnectionFields ConnectionFields { get; } = new("1433", "_Database name",
        TrustServerCertificateLabel: "Trust server certificate",
        TrustServerCertificateToolTip: "For a local development server with a self-signed certificate.");
    public IDatabaseMetadata Metadata => metadata;
    public string DefaultSchema(DatabaseConnectionSettings settings) => "dbo";

    public string BuildConnectionString(DatabaseConnectionSettings settings, string password) =>
        SqlServerConnectionStrings.Build(settings.Host, settings.Port, settings.Database, settings.Username, password,
            settings.TrustServerCertificate);

    public Task TestConnectionAsync(string connectionString) => SqlServerConnectionStrings.TestConnectionAsync(connectionString);
    public IQuerySession CreateSession(string connectionString) => new SqlServerSession(connectionString);
    public Task<ExecutionPlan> ReadEstimatedPlanAsync(string connectionString, string sql, CancellationToken cancellationToken) =>
        SqlServerExecutionPlans.ReadEstimatedAsync(connectionString, sql, cancellationToken);

}
