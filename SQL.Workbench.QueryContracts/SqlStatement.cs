namespace SqlWorkbench.DatabaseProviders.Contracts;

public enum SqlOperation
{
    Read,
    Write,
    Commit,
    Rollback,
    AccessControl,
    SchemaDefinition
}

public readonly record struct SqlStatement(string Text, SqlOperation Operation)
{
    public bool EndsTransaction => Operation is SqlOperation.Commit or SqlOperation.Rollback;
}
