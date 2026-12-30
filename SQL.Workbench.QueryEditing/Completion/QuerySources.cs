using static SqlWorkbench.QueryEditing.SqlTokenSearch;

using SqlWorkbench.DatabaseProviders.Contracts;

namespace SqlWorkbench.QueryEditing.Completion;

internal sealed class QuerySources(CompletionDialectRules dialectRules)
{
    public List<SqlCompletionSource> Read(SqlToken[] body, string? defaultSchema,
        IReadOnlyDictionary<string, SqlCompletionSource> ctes)
    {
        var sources = new List<SqlCompletionSource>();
        bool inFrom = false;
        for (int i = 0; i < body.Length; i++)
        {
            string word = body[i].Text.ToUpperInvariant();
            if (dialectRules.EndsFromClause(word))
            {
                inFrom = false;
            }
            if (dialectRules.IsSourceIntroducer(word) || (word == "," && inFrom))
            {
                inFrom = word is "FROM" or "JOIN" || inFrom;
                var source = ReadSource(body, i + 1, defaultSchema, ctes);
                if (source != null)
                {
                    sources.Add(source);
                }
            }
            if (word == "(" && FindClosingParenthesis(body, i) is int close && close >= 0)
            {
                i = close;
            }
        }
        return sources;
    }

    private SqlCompletionSource? ReadSource(SqlToken[] tokens, int start, string? defaultSchema,
        IReadOnlyDictionary<string, SqlCompletionSource> ctes)
    {
        if (IsWord(tokens, start, "(") && FindClosingParenthesis(tokens, start) is int close && close >= 0 &&
            IsAlias(tokens, AliasIndex(tokens, close + 1)))
        {
            return ReadProjection(dialectRules.ReadName(tokens[AliasIndex(tokens, close + 1)].Text),
                tokens[(start + 1)..close], defaultSchema, ctes);
        }
        if (!dialectRules.IsIdentifierAt(tokens, start))
        {
            return null;
        }

        string? schema = defaultSchema;
        string name = dialectRules.ReadName(tokens[start].Text);
        int next = start + 1;
        bool qualified = IsWord(tokens, next, ".");
        if (qualified)
        {
            if (!dialectRules.IsIdentifierAt(tokens, next + 1))
            {
                return null;
            }
            schema = name;
            name = dialectRules.ReadName(tokens[next + 1].Text);
            next += 2;
        }
        if (IsWord(tokens, next, "@"))
        {
            return null;
        }
        if (IsWord(tokens, next, "AS"))
        {
            next++;
        }
        bool hasAlias = IsAlias(tokens, next);
        string alias = hasAlias ? dialectRules.ReadName(tokens[next].Text) : name;
        if (!qualified && ctes.TryGetValue(name, out var cte))
        {
            return cte with { Alias = alias, Reference = dialectRules.Format(alias) };
        }
        return schema == null ? null : new SqlCompletionSource(alias, new DatabaseObject(schema, name, ""), [],
            dialectRules.Format(alias));
    }

    public SqlCompletionSource ReadProjection(string alias, SqlToken[] inner, string? defaultSchema,
        IReadOnlyDictionary<string, SqlCompletionSource> ctes)
    {
        var columns = new List<string>();
        int start = Array.FindIndex(inner, token => token.Text.Equals("SELECT", StringComparison.OrdinalIgnoreCase)) + 1;
        if (start > 0 && (IsWord(inner, start, "DISTINCT") || IsWord(inner, start, "ALL")))
        {
            start++;
        }
        if (start > 0 && IsWord(inner, start, "*") && IsWord(inner, start + 1, "FROM") &&
            ReadSource(inner, start + 2, defaultSchema, ctes) is { } source &&
            !inner.Skip(start + 2).Any(token => token.Text.Equals("JOIN", StringComparison.OrdinalIgnoreCase) || token.Text == ","))
        {
            return source with { Alias = alias, Reference = dialectRules.Format(alias) };
        }
        for (int i = start; start > 0 && i <= inner.Length; i++)
        {
            if (i == inner.Length || IsWord(inner, i, ",") || IsWord(inner, i, "FROM"))
            {
                if (TryReadProjectedColumnName(inner, start, i, out string? columnName))
                {
                    columns.Add(columnName);
                }
                start = i + 1;
                if (IsWord(inner, i, "FROM"))
                {
                    break;
                }
            }
            else if (IsWord(inner, i, "(") && FindClosingParenthesis(inner, i) is int close && close >= 0)
            {
                i = close;
            }
        }
        return new SqlCompletionSource(alias, null, [.. columns.Distinct(dialectRules.Comparer)], dialectRules.Format(alias));
    }

    private bool TryReadProjectedColumnName(SqlToken[] tokens, int start, int end,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? name)
    {
        name = null;
        int last = end - 1;
        if (last < start || !dialectRules.IsIdentifierAt(tokens, last))
        {
            return false;
        }

        int previous = last - 1;
        bool hasColumnName = last == start ||
            IsWord(tokens, previous, "AS") ||
            IsWord(tokens, previous, ".") ||
            (tokens[previous].End < tokens[last].Index &&
             (dialectRules.IsIdentifierAt(tokens, previous) || IsWord(tokens, previous, ")")));
        if (hasColumnName)
        {
            name = dialectRules.ReadName(tokens[last].Text);
        }
        return hasColumnName;
    }

    private bool IsAlias(SqlToken[] tokens, int index) =>
        dialectRules.IsIdentifierAt(tokens, index) && !dialectRules.IsRelationBoundary(tokens[index].Text);

    private static int AliasIndex(SqlToken[] tokens, int index) => IsWord(tokens, index, "AS") ? index + 1 : index;
}
