using SqlWorkbench.DatabaseProviders.Oracle.QueryExecution.Connections;
using SqlWorkbench.DatabaseProviders.Oracle.QueryExecution.Metadata;
using SqlWorkbench.DatabaseProviders.Oracle.QueryExecution.Plans;
using SqlWorkbench.DatabaseProviders.Oracle.QueryExecution.Queries;
using SqlWorkbench.DatabaseProviders.QueryExecution.Plans;

namespace SqlWorkbench.DatabaseProviders;

internal sealed class OracleDatabaseProvider : IDatabaseProvider
{
    private readonly OracleMetadata metadata = new();

    public string Id => BuiltInDatabaseIds.Oracle;
    public string Name => "Oracle";
    public bool IsDefault => true;
    public ConnectionFields ConnectionFields { get; } = new("1521", "_Service name",
        new ConnectionAliasFields("TNS alias", "TNS _alias", "tnsnames.ora _folder (optional)",
            "tnsnames.ora", "Choose file…", "Leave blank to search the Oracle driver's default locations."))
    {
        DirectModeLabel = "Host and service"
    };
    public IDatabaseMetadata Metadata => metadata;
    public string DefaultSchema(DatabaseConnectionSettings settings) => settings.Username;

    public string BuildConnectionString(DatabaseConnectionSettings settings, string password) => settings.ConnectionAlias is { } alias
        ? OracleConnectionStrings.BuildTns(alias, settings.AliasDirectory, settings.Username, password)
        : OracleConnectionStrings.BuildDirect(settings.Host, settings.Port, settings.Database, settings.Username, password);

    public IReadOnlyList<string> ReadConnectionAliases(string directory)
    {
        string? file = TnsNames.FindFile(directory);
        return file == null ? [] : TnsNames.ReadAliases(file);
    }

    public Task TestConnectionAsync(string connectionString) => OracleConnectionStrings.TestConnectionAsync(connectionString);
    public IQuerySession CreateSession(string connectionString) => new OracleSession(connectionString);
    public Task<ExecutionPlan> ReadEstimatedPlanAsync(string connectionString, string sql, CancellationToken cancellationToken) =>
        OracleExecutionPlans.ReadAsync(connectionString, sql, cancellationToken);
}
