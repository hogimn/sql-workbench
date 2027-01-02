using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.QueryEditing;

namespace SqlWorkbench.Queries;

internal enum SqlRunMode
{
    Statement,
    StatementWithStatistics,
    Script
}

internal sealed class SqlRunRequest
{
    private readonly IReadOnlyList<SqlStatement> statements;
    private readonly IReadOnlyList<string>[] bindNamesByStatement;
    private readonly IReadOnlyList<SqlObjectReference>[] objectReferencesByStatement;
    private readonly StringComparer identifierComparer;

    public SqlRunMode Mode { get; }
    public bool IsScript => Mode == SqlRunMode.Script;
    public bool CollectStatistics => Mode == SqlRunMode.StatementWithStatistics;
    public IReadOnlyList<string> BindNames { get; }

    private SqlRunRequest(SqlRunMode mode, IReadOnlyList<SqlStatement> statements, ISqlDialect dialect)
    {
        Mode = mode;
        this.statements = statements;
        identifierComparer = dialect.IdentifierComparer;
        bindNamesByStatement = [.. statements.Select(statement => dialect.FindBindNames(statement.Text))];
        objectReferencesByStatement = [.. statements.Select(statement => dialect.FindObjectReferences(statement.Text))];
        BindNames = [.. bindNamesByStatement.SelectMany(names => names).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    public static SqlRunRequest Prepare(string sql, int caret, string selection, SqlRunMode mode, ISqlDialect dialect)
    {
        if (mode == SqlRunMode.Script)
        {
            return new SqlRunRequest(mode, dialect.SelectScript(sql, selection), dialect);
        }

        var statement = dialect.SelectStatement(sql, caret, selection);
        if (mode == SqlRunMode.StatementWithStatistics && !dialect.CanExplain(statement))
        {
            throw new InvalidOperationException("Run with stats requires one SELECT query.");
        }

        return new SqlRunRequest(mode, [statement], dialect);
    }

    public IReadOnlyList<SqlCommandRequest> CreateCommands(IReadOnlyDictionary<string, QueryParameter> bindValues)
    {
        var commands = new List<SqlCommandRequest>(statements.Count);
        for (int index = 0; index < statements.Count; index++)
        {
            var binds = bindNamesByStatement[index].Select(name => bindValues[name]).ToArray();
            commands.Add(new SqlCommandRequest(statements[index], binds));
        }
        return commands;
    }

    public IReadOnlyList<SqlObjectReference> ObjectReferencesForCompletedStatements(int completedCount)
    {
        var references = new List<SqlObjectReference>();
        var seen = new HashSet<string>(identifierComparer);
        for (int index = 0; index < Math.Min(completedCount, objectReferencesByStatement.Length); index++)
        {
            foreach (SqlObjectReference reference in objectReferencesByStatement[index])
            {
                string key = $"{reference.Database}\0{reference.Schema}\0{reference.Name}";
                if (seen.Add(key))
                {
                    references.Add(reference);
                }
            }
        }
        return references;
    }
}
