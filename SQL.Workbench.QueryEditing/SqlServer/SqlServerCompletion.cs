using Microsoft.SqlServer.TransactSql.ScriptDom;
using SqlWorkbench.QueryEditing.Completion;
using SqlWorkbench.DatabaseProviders.Contracts;

namespace SqlWorkbench.QueryEditing.SqlServer;

public static class SqlServerCompletion
{
    private static readonly CompletionDialectRules Rules = new(
        SqlServerIdentifier.IsIdentifier, SqlServerIdentifier.ReadName, SqlServerIdentifier.Format,
        StringComparer.OrdinalIgnoreCase,
        ["FROM", "JOIN", "UPDATE", "INTO", "APPLY"],
        ["FROM", "JOIN", "UPDATE", "INTO", "APPLY"], ["WHERE", "GROUP", "ORDER", "HAVING", "SET", "OUTPUT"],
        [.. CompletionWords.RelationBoundaries, "APPLY", "EXCEPT", "OUTPUT", "PIVOT", "UNPIVOT"],
        ["UNION", "INTERSECT", "EXCEPT"]);
    private static readonly QueryScope QueryScope = new(Rules);

    public static SqlCompletionContext? GetContext(string sql, int caret, string? defaultSchema = null)
    {
        using var input = new StringReader(sql);
        var parserTokens = new TSql160Parser(initialQuotedIdentifiers: true).GetTokenStream(input, out var errors);
        if (errors.Count > 0)
        {
            return null;
        }

        var tokens = parserTokens.Where(token => !string.IsNullOrWhiteSpace(token.Text)).Select(token =>
        {
            bool isComment = token.TokenType is TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment;
            bool isQuoted = token.TokenType is TSqlTokenType.AsciiStringLiteral or TSqlTokenType.UnicodeStringLiteral
                or TSqlTokenType.QuotedIdentifier;
            return new SqlToken(token.Text, token.Offset, isComment, false, false, isQuoted,
                token.TokenType is TSqlTokenType.Semicolon or TSqlTokenType.Go,
                token.TokenType == TSqlTokenType.SingleLineComment);
        }).ToArray();

        int start = caret;
        while (start > 0 && IsNameCharacter(sql[start - 1]))
        {
            start--;
        }
        int end = caret;
        while (end < sql.Length && IsNameCharacter(sql[end]))
        {
            end++;
        }
        return CompletionContextReader.Read(sql, caret, tokens, QueryScope, defaultSchema ?? "", start, end);
    }

    private static bool IsNameCharacter(char value) => char.IsLetterOrDigit(value) || value is '_' or '@' or '#' or '$';
}
