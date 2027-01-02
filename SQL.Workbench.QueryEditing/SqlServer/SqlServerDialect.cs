using SqlWorkbench.DatabaseProviders.Contracts;

using SqlWorkbench.DatabaseProviders;

namespace SqlWorkbench.QueryEditing.SqlServer;

public sealed class SqlServerDialect : ISqlDialect
{
    public string ProviderId => BuiltInDatabaseIds.SqlServer;
    public StringComparer IdentifierComparer => StringComparer.OrdinalIgnoreCase;
    public IReadOnlyList<string> HighlightKeywords => SqlServerVocabulary.HighlightKeywords;
    public bool HighlightsAlternativeStringQuotes => false;
    public bool HighlightsBracketedIdentifiers => true;
    public IReadOnlyList<string> CompletionKeywords => SqlServerVocabulary.CompletionKeywords;

    public string FormatSql(string text) => QueryFormatting.Format(text, SQL.Formatter.Language.Dialect.TSql);
    public string FormatIdentifier(string name) => SqlServerIdentifier.Format(name);

    public SqlStatement SelectStatement(string text, int caret, string selection) => SqlServerQueryText.SelectStatement(text, caret, selection);
    public IReadOnlyList<SqlStatement> SelectScript(string text, string selection) => SqlServerQueryText.SelectScript(text, selection);
    public IReadOnlyList<SqlObjectReference> FindObjectReferences(string text) => SqlServerQueryText.FindObjectReferences(text);
    public IReadOnlyList<string> FindBindNames(string text) => SqlServerQueryText.BindNames(text);
    public SqlCompletionContext? GetCompletionContext(string text, int caret, string? defaultSchema) =>
        SqlServerCompletion.GetContext(text, caret, defaultSchema);
    public IEnumerable<SqlCompletionItem> ExpressionSuggestions() =>
        CompletionExpressionSuggestions.Create(SqlServerVocabulary.CompletionFunctions,
            SqlServerVocabulary.CompletionExpressions, "SQL Server");
    public bool CanExplain(SqlStatement statement) => statement.Operation == SqlOperation.Read && SqlServerQueryText.IsPlanQuery(statement.Text);
}
