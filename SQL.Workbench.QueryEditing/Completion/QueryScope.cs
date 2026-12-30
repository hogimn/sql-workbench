using static SqlWorkbench.QueryEditing.SqlTokenSearch;
using SqlWorkbench.DatabaseProviders.Contracts;

namespace SqlWorkbench.QueryEditing.Completion;

internal sealed class QueryScope(CompletionDialectRules dialectRules)
{
    private readonly QuerySources sourcesReader = new(dialectRules);
    public CompletionDialectRules Rules => dialectRules;

    public (List<SqlCompletionSource> Sources, IReadOnlyList<string> LocalObjects) Read(
        SqlToken[] tokens, int caret, string? defaultSchema, Dictionary<string, SqlCompletionSource> inherited)
    {
        if (tokens.Length == 0)
        {
            return ([], []);
        }

        var commonTables = new Dictionary<string, SqlCompletionSource>(inherited, dialectRules.Comparer);
        var (queryStart, queryInsideWith) = ReadCommonTableExpressions(tokens, caret, defaultSchema, commonTables);
        if (queryInsideWith != null)
        {
            return Read(queryInsideWith, caret, defaultSchema, commonTables);
        }

        var (branch, nestedQuery) = FindQueryBranch(tokens[queryStart..], caret);
        var sources = sourcesReader.Read(branch, defaultSchema, commonTables);
        if (nestedQuery == null)
        {
            return (sources, [.. commonTables.Keys]);
        }

        var innerScope = Read(nestedQuery.Tokens, caret, defaultSchema, commonTables);
        if (nestedQuery.CanSeeOuterSources)
        {
            AddOuterSources(innerScope.Sources, sources);
        }
        return innerScope;
    }

    private (int QueryStart, SqlToken[]? QueryInsideWith) ReadCommonTableExpressions(
        SqlToken[] tokens, int caret, string? defaultSchema, Dictionary<string, SqlCompletionSource> commonTables)
    {
        if (!IsWord(tokens, 0, "WITH"))
        {
            return (0, null);
        }

        int queryStart = 0;
        int index = 1;
        while (dialectRules.IsIdentifierAt(tokens, index))
        {
            string name = dialectRules.ReadName(tokens[index++].Text);
            string[] columnNames = [];
            if (IsWord(tokens, index, "("))
            {
                int closingColumns = FindClosingParenthesis(tokens, index);
                if (closingColumns < 0)
                {
                    break;
                }

                columnNames =
                [
                    .. tokens[(index + 1)..closingColumns]
                        .Where(token => dialectRules.IsIdentifier(token.Text))
                        .Select(token => dialectRules.ReadName(token.Text))
                ];
                index = closingColumns + 1;
            }

            int openingBody = index + 1;
            if (!IsWord(tokens, index, "AS") || !IsWord(tokens, openingBody, "("))
            {
                break;
            }

            int closingBody = FindClosingParenthesis(tokens, openingBody);
            if (closingBody < 0)
            {
                return (queryStart, tokens[(openingBody + 1)..]);
            }

            var body = tokens[(openingBody + 1)..closingBody];
            if (tokens[openingBody].Index < caret && caret <= tokens[closingBody].Index)
            {
                return (queryStart, body);
            }

            commonTables[name] = columnNames.Length > 0
                ? new SqlCompletionSource(name, null, columnNames, dialectRules.Format(name))
                : sourcesReader.ReadProjection(name, body, defaultSchema, commonTables);
            queryStart = closingBody + 1;
            if (!IsWord(tokens, queryStart, ","))
            {
                break;
            }
            index = queryStart + 1;
        }

        return (queryStart, null);
    }

    private void AddOuterSources(List<SqlCompletionSource> innerSources, List<SqlCompletionSource> outerSources)
    {
        var innerAliases = innerSources.Select(source => source.Alias).ToHashSet(dialectRules.Comparer);
        int outerLevel = innerSources.Count == 0 ? 1 : innerSources.Max(source => source.OuterLevels) + 1;
        innerSources.AddRange(outerSources.Where(source => !innerAliases.Contains(source.Alias))
            .Select(source => source with { OuterLevels = outerLevel }));
    }

    private (SqlToken[] Branch, NestedQuery? Nested) FindQueryBranch(
        SqlToken[] body, int caret)
    {
        int branchStart = 0;
        int branchEnd = body.Length;
        NestedQuery? nested = null;
        bool fromClause = false;
        for (int i = 0; i < body.Length; i++)
        {
            string word = body[i].Text.ToUpperInvariant();
            if (word is "FROM" or "JOIN")
            {
                fromClause = true;
            }
            else if (word is "WHERE" or "ON" or "SELECT" or "GROUP" or "ORDER" or "HAVING")
            {
                fromClause = false;
            }
            if (IsWord(body, i, "(") && FindClosingParenthesis(body, i) is int close && close >= 0)
            {
                if (body[i].Index < caret && caret <= body[close].Index &&
                    (IsWord(body, i + 1, "SELECT") || IsWord(body, i + 1, "WITH")))
                {
                    bool inlineView = IsWord(body, i - 1, "FROM") || IsWord(body, i - 1, "JOIN") ||
                        (fromClause && IsWord(body, i - 1, ","));
                    nested = new NestedQuery(body[(i + 1)..close], CanSeeOuterSources: !inlineView);
                }
                i = close;
            }
            else if (dialectRules.IsSetOperator(word))
            {
                if (body[i].Index < caret)
                {
                    branchStart = i + 1;
                }
                else
                {
                    branchEnd = i;
                    break;
                }
            }
        }
        return (body[branchStart..branchEnd], nested);
    }

    private sealed record NestedQuery(SqlToken[] Tokens, bool CanSeeOuterSources);
}
