using SqlWorkbench.DatabaseProviders.QueryExecution.Plans;

namespace SqlWorkbench.DatabaseProviders;

public interface IDatabaseProvider
{
    string Id { get; }
    string Name { get; }
    bool IsDefault => false;
    ConnectionFields ConnectionFields { get; }
    IReadOnlyList<ConnectionOption> ConnectionOptions => [];
    IDatabaseMetadata Metadata { get; }
    string DefaultSchema(DatabaseConnectionSettings settings);
    string BuildConnectionString(DatabaseConnectionSettings settings, string password);
    Task TestConnectionAsync(string connectionString);
    IQuerySession CreateSession(string connectionString);
    Task<ExecutionPlan> ReadEstimatedPlanAsync(string connectionString, string sql, CancellationToken cancellationToken) =>
        Task.FromException<ExecutionPlan>(new NotSupportedException("Estimated execution plans are not supported by this database."));
    IReadOnlyList<string> ReadConnectionAliases(string directory) => [];
}

public sealed record ConnectionAliasFields(string ModeLabel, string NameLabel, string DirectoryLabel, string FileName,
    string BrowseTitle, string DirectoryToolTip);

public sealed record ConnectionFields(string DefaultPort, string DatabaseLabel, ConnectionAliasFields? Aliases = null,
    string? TrustServerCertificateLabel = null, string? TrustServerCertificateToolTip = null)
{
    public string DirectModeLabel { get; init; } = "Host and database";
}

public sealed record ConnectionOption(string Key, string Label, string DefaultValue = "");
