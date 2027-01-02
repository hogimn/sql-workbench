using SqlWorkbench.DatabaseProviders.Contracts;

namespace SqlWorkbench.QueryEditing;

public interface ISqlDialect
{
    string ProviderId { get; }
    StringComparer IdentifierComparer { get; }
    IReadOnlyList<string> HighlightKeywords { get; }
    bool HighlightsAlternativeStringQuotes { get; }
    bool HighlightsBracketedIdentifiers { get; }
    IReadOnlyList<string> CompletionKeywords { get; }
    string FormatSql(string text);
    string FormatIdentifier(string name);
    string FormatQualifiedName(DatabaseObject item) => item.Schema.Length == 0
        ? FormatIdentifier(item.Name)
        : $"{FormatIdentifier(item.Schema)}.{FormatIdentifier(item.Name)}";
    string SelectAll(DatabaseObject item) => $"SELECT * FROM {FormatQualifiedName(item)}";
    SqlStatement SelectStatement(string text, int caret, string selection);
    IReadOnlyList<SqlStatement> SelectScript(string text, string selection);
    IReadOnlyList<SqlObjectReference> FindObjectReferences(string text) => [];
    IReadOnlyList<string> FindBindNames(string text);
    SqlCompletionContext? GetCompletionContext(string text, int caret, string? defaultSchema);
    IEnumerable<SqlCompletionItem> ExpressionSuggestions();
    bool CanExplain(SqlStatement statement) => false;
}
