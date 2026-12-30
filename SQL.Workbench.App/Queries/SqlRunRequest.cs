using SqlWorkbench.DatabaseProviders.Contracts;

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

    public SqlRunMode Mode { get; }
    public bool IsScript => Mode == SqlRunMode.Script;
    public bool CollectStatistics => Mode == SqlRunMode.StatementWithStatistics;
    public IReadOnlyList<string> BindNames { get; }

    private SqlRunRequest(SqlRunMode mode, IReadOnlyList<SqlStatement> statements, ISqlDialect dialect)
    {
        Mode = mode;
        this.statements = statements;
        bindNamesByStatement = [.. statements.Select(statement => dialect.FindBindNames(statement.Text))];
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
}
