using SqlWorkbench.DatabaseProviders.Contracts;

using SqlWorkbench.DatabaseProviders;

namespace SqlWorkbench.QueryEditing.Oracle;

public sealed class OracleDialect : ISqlDialect
{
    public string ProviderId => BuiltInDatabaseIds.Oracle;
    public StringComparer IdentifierComparer => StringComparer.Ordinal;
    public IReadOnlyList<string> HighlightKeywords => OracleVocabulary.HighlightKeywords;
    public bool HighlightsAlternativeStringQuotes => true;
    public bool HighlightsBracketedIdentifiers => false;
    public IReadOnlyList<string> CompletionKeywords => OracleVocabulary.CompletionKeywords;

    public string FormatSql(string text) => QueryFormatting.Format(text);
    public string FormatIdentifier(string name) => OracleIdentifier.Format(name);
    public SqlStatement SelectStatement(string text, int caret, string selection) => OracleQueryText.SelectStatement(text, caret, selection);
    public IReadOnlyList<SqlStatement> SelectScript(string text, string selection) => OracleQueryText.SelectScript(text, selection);
    public IReadOnlyList<SqlObjectReference> FindObjectReferences(string text) => OracleQueryText.FindObjectReferences(text);
    public IReadOnlyList<string> FindBindNames(string text) => OracleQueryText.BindNames(text);

    public SqlCompletionContext? GetCompletionContext(string text, int caret, string? defaultSchema) =>
        OracleQueryText.CompletionContext(text, caret, defaultSchema?.ToUpperInvariant());

    public IEnumerable<SqlCompletionItem> ExpressionSuggestions() =>
        CompletionExpressionSuggestions.Create(OracleVocabulary.CompletionFunctions,
            OracleVocabulary.CompletionExpressions, "Oracle SQL");

    public bool CanExplain(SqlStatement statement) => statement.Operation == SqlOperation.Read;
}
