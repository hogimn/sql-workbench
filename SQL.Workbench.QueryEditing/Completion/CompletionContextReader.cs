using SqlWorkbench.DatabaseProviders.Contracts;

namespace SqlWorkbench.QueryEditing.Completion;

internal static class CompletionContextReader
{
    public static SqlCompletionContext? Read(string text, int caret, SqlToken[] tokens, QueryScope queryScope,
        string? defaultSchema, int prefixStart, int prefixEnd)
    {
        if (IsSuppressedAtCaret(tokens, caret))
        {
            return null;
        }

        var rules = queryScope.Rules;
        var statement = StatementAtCaret(tokens, caret);
        bool afterObjectKeyword = prefixEnd == caret && prefixStart < caret &&
            rules.IsObjectPosition(text[prefixStart..caret]);
        if (afterObjectKeyword)
        {
            prefixStart = caret;
        }
        var beforePrefix = statement.Where(token => token.Index < prefixStart).ToArray();
        int preceding = beforePrefix.Length - 1;
        string? qualifier = ReadQualifier(beforePrefix, preceding, rules);
        string? qualifierOwner = qualifier == null ? null : ReadQualifier(beforePrefix, preceding - 2, rules);
        if (qualifier != null)
        {
            preceding -= qualifierOwner == null ? 2 : 4;
        }

        string? precedingWord = preceding >= 0 ? beforePrefix[preceding].Text.ToUpperInvariant() : null;
        var (sources, localObjects) = queryScope.Read(statement, caret, defaultSchema, []);
        return new SqlCompletionContext(prefixStart, prefixEnd, text[prefixStart..caret], qualifier, qualifierOwner,
            sources, localObjects, rules.IsObjectPosition(precedingWord), JoinPosition: precedingWord == "ON")
        {
            InsertLeadingSpace = afterObjectKeyword
        };
    }

    private static SqlToken[] StatementAtCaret(SqlToken[] tokens, int caret)
    {
        var statementTokens = tokens.Where(token => !token.IsComment).ToArray();
        int previousSeparator = Array.FindLastIndex(statementTokens,
            token => token.IsStatementSeparator && token.Index < caret);
        int nextSeparator = Array.FindIndex(statementTokens, previousSeparator + 1, token => token.IsStatementSeparator);
        return statementTokens[(previousSeparator + 1)..(nextSeparator < 0 ? statementTokens.Length : nextSeparator)];
    }

    private static string? ReadQualifier(SqlToken[] tokens, int dotIndex, CompletionDialectRules rules) =>
        IsWord(tokens, dotIndex, ".") && rules.IsIdentifierAt(tokens, dotIndex - 1)
            ? rules.ReadName(tokens[dotIndex - 1].Text)
            : null;

    private static bool IsWord(SqlToken[] tokens, int index, string word) =>
        index >= 0 && index < tokens.Length && tokens[index].Text.Equals(word, StringComparison.OrdinalIgnoreCase);

    private static bool SuppressesCompletion(SqlToken token, int caret)
    {
        if (token.Index >= caret)
        {
            return false;
        }

        if (token.IsIncomplete)
        {
            return true;
        }
        if (!(token.IsComment || token.IsQuoted))
        {
            return false;
        }

        return caret < token.End || (caret == token.End && token.SuppressAtEnd);
    }

    public static bool IsSuppressedAtCaret(SqlToken[] tokens, int caret) =>
        tokens.Any(token => SuppressesCompletion(token, caret));
}
