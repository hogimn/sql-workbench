using SqlWorkbench.DatabaseProviders.Contracts;

namespace SqlWorkbench.QueryEditing.Oracle;

public static class OracleQueryText
{
    public static IReadOnlyList<string> BindNames(string text) =>
        [.. OracleTokens.Read(text).Where(token => token.IsBind)
            .Select(token => token.Text[1..]).Distinct(StringComparer.OrdinalIgnoreCase)];

    public static SqlStatement SelectStatement(string text, int caret, string selection) =>
        OracleStatements.SelectStatement(text, caret, selection);

    public static IReadOnlyList<SqlStatement> SelectScript(string text, string selection) =>
        OracleStatements.SelectScript(text, selection);

    public static SqlCompletionContext? CompletionContext(string text, int caret, string? defaultSchema) =>
        OracleCompletion.GetContext(text, caret, defaultSchema);
}
