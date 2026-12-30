using SqlWorkbench.DatabaseProviders.Contracts;

namespace SqlWorkbench.Connections;

internal sealed record TabConnection(Profile Profile, string ConnectionString)
{
    public IDatabaseProvider Database { get; init; } = DatabaseProviderCatalog.GetDatabase(Profile.Provider);
    public DatabaseConnectionSettings Settings { get; } = DatabaseConnectionSettingsMapper.FromProfile(Profile);
    public ISqlDialect Dialect => SqlDialectCatalog.Get(Database.Id);

    public IQuerySession CreateSession() => Database.CreateSession(ConnectionString);

    internal TabConnection(Profile profile, string connectionString, IDatabaseProvider database)
        : this(profile, connectionString) => Database = database;

    public string FormatQualifiedName(DatabaseObject item) => Dialect.FormatQualifiedName(item);

    public string SelectAll(DatabaseObject item) => Dialect.SelectAll(item);

    public string DefaultSchema => Database.DefaultSchema(Settings);

    public Task<List<ColumnInfo>> ReadColumnsAsync(DatabaseObject item) =>
        Database.Metadata.ReadColumnsAsync(ConnectionString, item);
}
