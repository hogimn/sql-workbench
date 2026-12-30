namespace SqlWorkbench.DatabaseProviders.QueryExecution.Queries;

public sealed record ColumnInfo(string Name, string Type, string Nullable, int? CharacterLength, int? Precision, int? Scale, string? TypeOwner);
