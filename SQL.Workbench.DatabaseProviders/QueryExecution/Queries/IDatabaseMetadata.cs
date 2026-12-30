using SqlWorkbench.DatabaseProviders.Contracts;

namespace SqlWorkbench.DatabaseProviders.QueryExecution.Queries;

public interface IDatabaseMetadata
{
    bool SupportsConstraints => false;
    bool SupportsIndexes => false;

    Task<List<string>> ReadSchemasAsync(string connectionString);
    Task<List<DatabaseObject>> ReadObjectsAsync(string connectionString, string schema);
    Task<List<ColumnInfo>> ReadColumnsAsync(string connectionString, DatabaseObject item);
    Task<List<ConstraintInfo>> ReadConstraintsAsync(string connectionString, DatabaseObject item) =>
        Task.FromResult<List<ConstraintInfo>>([]);
    Task<List<IndexInfo>> ReadIndexesAsync(string connectionString, DatabaseObject item) =>
        Task.FromResult<List<IndexInfo>>([]);
    Task<List<DatabaseObject>> FindCompletionObjectsAsync(string connectionString, string schema, string prefix);
    Task<List<(string Name, string Left, string Right)>> FindJoinColumnsAsync(
        string connectionString, DatabaseObject left, DatabaseObject right);
    Task<List<DatabaseTypeMember>> ReadTypeMembersAsync(string connectionString, string typeOwner, string typeName) =>
        Task.FromResult<List<DatabaseTypeMember>>([]);
}
