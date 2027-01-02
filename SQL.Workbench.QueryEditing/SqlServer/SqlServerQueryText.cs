using Microsoft.SqlServer.TransactSql.ScriptDom;
using SqlWorkbench.DatabaseProviders.Contracts;

namespace SqlWorkbench.QueryEditing.SqlServer;

public static class SqlServerQueryText
{
    public static bool IsPlanQuery(string sql) =>
        Parse(sql).Batches.SelectMany(batch => batch.Statements).ToArray() is [SelectStatement { Into: null }];

    public static SqlStatement SelectStatement(string text, int caret, string selection)
    {
        if (!string.IsNullOrWhiteSpace(selection))
        {
            var batches = SelectScript(selection, "");
            return batches.Count == 1 ? batches[0] : throw new InvalidOperationException("Select a single SQL Server batch.");
        }

        var statements = Parse(text).Batches.SelectMany(batch => batch.Statements).ToArray();
        if (statements.Length == 0)
        {
            throw new InvalidOperationException("Enter a SQL statement first.");
        }
        var statement = statements.LastOrDefault(item => item.StartOffset <= caret, statements[0]);
        return CreateStatement(text, statement, [statement]);
    }

    public static IReadOnlyList<SqlStatement> SelectScript(string text, string selection)
    {
        string sql = string.IsNullOrWhiteSpace(selection) ? text : selection;
        var statements = Parse(sql).Batches.Where(batch => batch.Statements.Count > 0)
            .Select(batch => CreateStatement(sql, batch, batch.Statements)).ToArray();
        return statements.Length == 0 ? throw new InvalidOperationException("Enter a SQL statement first.") : statements;
    }

    public static IReadOnlyList<string> BindNames(string sql)
    {
        var collector = new VariableCollector();
        Parse(sql).Accept(collector);
        return [.. collector.References.Where(name => !collector.Declarations.Contains(name))];
    }

    public static IReadOnlyList<SqlObjectReference> FindObjectReferences(string sql) =>
        SqlServerObjectReferences.Find(sql);

    private static TSqlScript Parse(string sql)
    {
        using var reader = new StringReader(sql);
        var script = (TSqlScript)new TSql160Parser(initialQuotedIdentifiers: true).Parse(reader, out var errors);
        if (errors.Count > 0)
        {
            var error = errors[0];
            throw new InvalidOperationException($"Line {error.Line}, column {error.Column}: {error.Message}");
        }
        for (int index = 0; index < script.ScriptTokenStream.Count; index++)
        {
            var token = script.ScriptTokenStream[index];
            if (token.TokenType == TSqlTokenType.Go &&
                script.ScriptTokenStream.Skip(index + 1).TakeWhile(next => next.Line == token.Line)
                    .Any(next => next.TokenType == TSqlTokenType.Integer))
            {
                throw new InvalidOperationException("GO repetition counts are unavailable. Repeat the batch explicitly.");
            }
        }
        return script;
    }

    private static SqlStatement CreateStatement(string sql, TSqlFragment fragment, IList<TSqlStatement> statements)
    {
        var operations = statements.Select(Classify).ToArray();
        SqlOperation operation = operations.Length == 1 ? operations[0]
            : operations.Contains(SqlOperation.Write) ? SqlOperation.Write
            : operations.Contains(SqlOperation.AccessControl) ? SqlOperation.AccessControl
            : operations.Contains(SqlOperation.SchemaDefinition) ? SqlOperation.SchemaDefinition
            : SqlOperation.Read;

        if (operation is not (SqlOperation.Commit or SqlOperation.Rollback) &&
            statements.Any(statement => statement is BeginTransactionStatement or CommitTransactionStatement
                or RollbackTransactionStatement or SaveTransactionStatement))
        {
            throw new InvalidOperationException("Run COMMIT or ROLLBACK separately. SQL Workbench starts transactions for data changes.");
        }

        return new SqlStatement(sql.Substring(fragment.StartOffset, fragment.FragmentLength), operation);
    }

    private static SqlOperation Classify(TSqlStatement statement) => statement switch
    {
        CommitTransactionStatement => SqlOperation.Commit,
        RollbackTransactionStatement { Name: null } => SqlOperation.Rollback,
        SecurityStatement => SqlOperation.AccessControl,
        _ when IsWrite(statement) => SqlOperation.Write,
        _ when IsSchemaDefinition(statement) => SqlOperation.SchemaDefinition,
        _ => SqlOperation.Read
    };

    private static bool IsWrite(TSqlStatement statement) =>
        statement is InsertStatement or UpdateStatement or DeleteStatement or MergeStatement or ExecuteStatement or UpdateTextStatement;

    private static bool IsSchemaDefinition(TSqlStatement statement)
    {
        string typeName = statement.GetType().Name;
        return statement is TruncateTableStatement || typeName.StartsWith("Create", StringComparison.Ordinal) ||
            typeName.StartsWith("Alter", StringComparison.Ordinal) || typeName.StartsWith("Drop", StringComparison.Ordinal);
    }

    private sealed class VariableCollector : TSqlFragmentVisitor
    {
        public HashSet<string> Declarations { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> References { get; } = new(StringComparer.OrdinalIgnoreCase);

        public override void ExplicitVisit(DeclareVariableElement node)
        {
            Declarations.Add(node.VariableName.Value);
            base.ExplicitVisit(node);
        }

        public override void ExplicitVisit(DeclareTableVariableBody node)
        {
            Declarations.Add(node.VariableName.Value);
            base.ExplicitVisit(node);
        }

        public override void ExplicitVisit(ProcedureParameter node)
        {
            Declarations.Add(node.VariableName.Value);
            base.ExplicitVisit(node);
        }

        public override void ExplicitVisit(ExecuteParameter node) => node.ParameterValue?.Accept(this);

        public override void ExplicitVisit(VariableReference node) => References.Add(node.Name);
    }
}
