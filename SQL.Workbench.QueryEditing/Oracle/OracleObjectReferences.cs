using SqlWorkbench.QueryEditing;

namespace SqlWorkbench.QueryEditing.Oracle;

internal static class OracleObjectReferences
{
    private static readonly HashSet<string> FromClauseTerminators = new(StringComparer.Ordinal)
    {
        "WHERE", "GROUP", "HAVING", "ORDER", "CONNECT", "START", "MODEL", "UNION", "MINUS",
        "INTERSECT", "FETCH", "OFFSET", "FOR", "RETURNING", "SET", "VALUES"
    };

    private static readonly HashSet<string> NonObjectSourceWords = new(StringComparer.Ordinal)
    {
        "AS", "ELSE", "END", "ON", "SELECT", "SET", "THEN", "VALUES", "WHEN", "WHERE"
    };

    public static IReadOnlyList<SqlObjectReference> Find(string sql)
    {
        SqlToken[] tokens = [.. OracleTokens.Read(sql).Where(token => !token.IsComment && !token.IsIncomplete)];
        var commonTableExpressions = FindCommonTableExpressions(tokens);
        var references = new List<SqlObjectReference>();
        var seen = new HashSet<SqlObjectReference>();

        for (int index = 0; index < tokens.Length; index++)
        {
            if (!IsKeyword(tokens[index], "FROM"))
            {
                if (IsKeyword(tokens[index], "JOIN") || IsKeyword(tokens[index], "UPDATE") ||
                    IsKeyword(tokens[index], "INTO") || IsKeyword(tokens[index], "USING"))
                {
                    AddReferenceAt(tokens, index + 1, commonTableExpressions, references, seen);
                }
                continue;
            }

            int sourceIndex = index + 1;
            if (IsKeywordAt(tokens, sourceIndex, "ONLY"))
            {
                sourceIndex++;
            }
            AddReferenceAt(tokens, sourceIndex, commonTableExpressions, references, seen);
            AddCommaSeparatedSources(tokens, sourceIndex, commonTableExpressions, references, seen);
        }

        return references;
    }

    private static void AddCommaSeparatedSources(SqlToken[] tokens, int firstSource,
        HashSet<string> commonTableExpressions, List<SqlObjectReference> references,
        HashSet<SqlObjectReference> seen)
    {
        int depth = 0;
        for (int index = firstSource; index < tokens.Length; index++)
        {
            SqlToken token = tokens[index];
            if (!token.IsQuoted && depth == 0 && FromClauseTerminators.Contains(token.Text.ToUpperInvariant()))
            {
                return;
            }
            if (token.Text == "(")
            {
                depth++;
            }
            else if (token.Text == ")")
            {
                if (depth == 0)
                {
                    return;
                }
                depth--;
            }
            else if (depth == 0 && token.Text == ",")
            {
                AddReferenceAt(tokens, index + 1, commonTableExpressions, references, seen);
            }
        }
    }

    private static void AddReferenceAt(SqlToken[] tokens, int index, HashSet<string> commonTableExpressions,
        List<SqlObjectReference> references, HashSet<SqlObjectReference> seen)
    {
        if (index >= tokens.Length || tokens[index].Text == "(" || !IsIdentifier(tokens[index]))
        {
            return;
        }

        string first = OracleIdentifier.ReadName(tokens[index].Text);
        if (!tokens[index].IsQuoted && NonObjectSourceWords.Contains(first))
        {
            return;
        }
        if (index + 1 < tokens.Length && tokens[index + 1].Text == "(" &&
            first is "TABLE" or "JSON_TABLE" or "XMLTABLE")
        {
            return;
        }

        string? schema = null;
        string name = first;
        int next = index + 1;
        while (next + 1 < tokens.Length && tokens[next].Text == "." && IsIdentifier(tokens[next + 1]))
        {
            schema = name;
            name = OracleIdentifier.ReadName(tokens[next + 1].Text);
            next += 2;
        }

        if (schema == null && commonTableExpressions.Contains(name))
        {
            return;
        }

        var reference = new SqlObjectReference(name, schema);
        if (seen.Add(reference))
        {
            references.Add(reference);
        }
    }

    private static HashSet<string> FindCommonTableExpressions(SqlToken[] tokens)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        for (int index = 0; index < tokens.Length; index++)
        {
            if (!IsKeyword(tokens[index], "WITH"))
            {
                continue;
            }

            int nameIndex = index + 1;
            while (nameIndex < tokens.Length && IsIdentifier(tokens[nameIndex]))
            {
                string name = OracleIdentifier.ReadName(tokens[nameIndex].Text);
                int next = nameIndex + 1;
                if (next < tokens.Length && tokens[next].Text == "(")
                {
                    next = FindClosingParenthesis(tokens, next) + 1;
                }
                if (!IsKeywordAt(tokens, next, "AS") || next + 1 >= tokens.Length || tokens[next + 1].Text != "(")
                {
                    break;
                }

                result.Add(name);
                int close = FindClosingParenthesis(tokens, next + 1);
                if (close < 0 || close + 1 >= tokens.Length || tokens[close + 1].Text != ",")
                {
                    break;
                }
                nameIndex = close + 2;
            }
        }
        return result;
    }

    private static int FindClosingParenthesis(SqlToken[] tokens, int open)
    {
        int depth = 0;
        for (int index = open; index < tokens.Length; index++)
        {
            if (tokens[index].Text == "(")
            {
                depth++;
            }
            else if (tokens[index].Text == ")" && --depth == 0)
            {
                return index;
            }
        }
        return -1;
    }

    private static bool IsIdentifier(SqlToken token) => !token.IsBind && OracleIdentifier.IsIdentifier(token.Text);

    private static bool IsKeywordAt(SqlToken[] tokens, int index, string value) =>
        index < tokens.Length && IsKeyword(tokens[index], value);

    private static bool IsKeyword(SqlToken token, string value) =>
        !token.IsQuoted && string.Equals(token.Text, value, StringComparison.OrdinalIgnoreCase);
}
