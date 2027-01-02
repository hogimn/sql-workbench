using Microsoft.SqlServer.TransactSql.ScriptDom;
using SqlWorkbench.QueryEditing;

namespace SqlWorkbench.QueryEditing.SqlServer;

internal static class SqlServerObjectReferences
{
    public static IReadOnlyList<SqlObjectReference> Find(string sql)
    {
        using var reader = new StringReader(sql);
        var script = (TSqlScript)new TSql160Parser(initialQuotedIdentifiers: true).Parse(reader, out var errors);
        if (errors.Count > 0)
        {
            return [];
        }

        var visitor = new TableReferenceCollector();
        script.Accept(visitor);
        return [.. visitor.References
            .OrderBy(item => item.Start)
            .Select(item => item.Reference)
            .Where(reference => reference.Schema != null || !visitor.CommonTableExpressions.Contains(reference.Name))
            .Distinct()];
    }

    private sealed class TableReferenceCollector : TSqlFragmentVisitor
    {
        public HashSet<string> CommonTableExpressions { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<(int Start, SqlObjectReference Reference)> References { get; } = [];

        public override void ExplicitVisit(CommonTableExpression node)
        {
            CommonTableExpressions.Add(node.ExpressionName.Value);
            base.ExplicitVisit(node);
        }

        public override void ExplicitVisit(NamedTableReference node)
        {
            var identifiers = node.SchemaObject.Identifiers;
            if (identifiers.Count > 0)
            {
                string name = identifiers[^1].Value;
                string? schema = identifiers.Count > 1 ? identifiers[^2].Value : null;
                string? database = identifiers.Count > 2 ? identifiers[^3].Value : null;
                References.Add((node.StartOffset, new SqlObjectReference(name, schema, database)));
            }
            base.ExplicitVisit(node);
        }
    }
}
