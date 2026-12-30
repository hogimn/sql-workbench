namespace SqlWorkbench.DatabaseProviders.QueryExecution.Queries;

public sealed record ConstraintInfo(string Name, string Type, string? Column, int? Position, string Status,
    string? ReferencedOwner, string? ReferencedConstraint);

public sealed record IndexInfo(string Name, string Type, string Uniqueness, string? Column, int? Position, string? Direction);
