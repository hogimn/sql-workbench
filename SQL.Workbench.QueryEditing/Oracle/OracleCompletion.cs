using SqlWorkbench.QueryEditing.Completion;
using SqlWorkbench.DatabaseProviders.Contracts;

namespace SqlWorkbench.QueryEditing.Oracle;

internal static class OracleCompletion
{
    private static readonly CompletionDialectRules Rules = new(
        OracleIdentifier.IsIdentifier, OracleIdentifier.ReadName, OracleIdentifier.Format,
        StringComparer.Ordinal,
        ["FROM", "JOIN", "UPDATE", "INTO", "TABLE"],
        ["FROM", "JOIN", "UPDATE", "INTO"], ["WHERE", "GROUP", "ORDER", "HAVING", "SET", "RETURNING"],
        [.. CompletionWords.RelationBoundaries,
            "NATURAL", "CONNECT", "START", "MINUS", "PIVOT", "UNPIVOT", "MODEL", "SAMPLE", "RETURNING"],
        ["UNION", "INTERSECT", "MINUS"]);
    private static readonly QueryScope QueryScope = new(Rules);

    public static SqlCompletionContext? GetContext(string text, int caret, string? defaultSchema)
    {
        var tokens = OracleTokens.Read(text);
        if (CompletionContextReader.IsSuppressedAtCaret(tokens, caret))
        {
            return null;
        }

        int bindIndex = Array.FindIndex(tokens, token => token.ContainsCaret(caret) && (token.IsBind || token.Text == ":"));
        if (bindIndex >= 0)
        {
            var bind = tokens[bindIndex];
            string bindPrefix = text[bind.Index..caret];
            var variables = OracleQueryText.BindNames(text.Remove(bind.Index, bind.Length));
            return new SqlCompletionContext(bind.Index, bind.End, bindPrefix, null, null, [], [], false,
                BindSuggestions: [.. variables.Select(name => ":" + name)]);
        }

        int identifierIndex = Array.FindIndex(tokens, token =>
            token.ContainsCaret(caret) && !token.Text.StartsWith('"') && OracleIdentifier.IsIdentifier(token.Text));
        int start = identifierIndex >= 0 ? tokens[identifierIndex].Index : caret;
        int end = identifierIndex >= 0 ? tokens[identifierIndex].End : caret;

        return CompletionContextReader.Read(text, caret, tokens, QueryScope, defaultSchema, start, end);
    }
}
