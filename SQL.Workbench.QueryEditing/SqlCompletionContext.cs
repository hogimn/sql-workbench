using SqlWorkbench.DatabaseProviders.Contracts;

namespace SqlWorkbench.QueryEditing;

public sealed record SqlCompletionContext(int Start, int End, string Prefix, string? Qualifier, string? QualifierOwner,
    IReadOnlyList<SqlCompletionSource> Sources, IReadOnlyList<string> LocalObjects, bool ObjectPosition,
    bool JoinPosition = false, IReadOnlyList<string>? BindSuggestions = null)
{
    public bool InsertLeadingSpace { get; init; }
}

public sealed record SqlCompletionSource(string Alias, DatabaseObject? Table, IReadOnlyList<string> ProjectedColumns,
    string Reference, int OuterLevels = 0);
