using SqlWorkbench.DatabaseProviders.Contracts;

namespace SqlWorkbench.QueryEditing;

internal static class CompletionExpressionSuggestions
{
    public static IEnumerable<SqlCompletionItem> Create(
        IReadOnlyList<string> functions, IReadOnlyList<string> expressions, string dialectName) =>
        functions.Select(name => new SqlCompletionItem(name, name + "()", $"{dialectName} function", 1, CaretFromEnd: 1))
            .Concat(expressions.Select(name => new SqlCompletionItem(name, name, $"{dialectName} expression", 1)));
}
