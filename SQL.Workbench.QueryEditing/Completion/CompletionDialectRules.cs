namespace SqlWorkbench.QueryEditing.Completion;

internal sealed record CompletionDialectRules(
    Func<string, bool> IsIdentifier, Func<string, string> ReadName,
    Func<string, string> Format, StringComparer Comparer,
    IReadOnlyList<string> ObjectPositionKeywords, IReadOnlyList<string> SourceIntroducers,
    IReadOnlyList<string> FromClauseEndKeywords,
    IReadOnlyList<string> RelationBoundaries, IReadOnlyList<string> SetOperators)
{
    public bool IsIdentifierAt(SqlToken[] tokens, int index) =>
        index >= 0 && index < tokens.Length && IsIdentifier(tokens[index].Text);

    public bool IsObjectPosition(string? text) => text != null && ObjectPositionKeywords.Contains(text, StringComparer.OrdinalIgnoreCase);
    public bool IsSourceIntroducer(string text) => SourceIntroducers.Contains(text, StringComparer.OrdinalIgnoreCase);
    public bool EndsFromClause(string text) => FromClauseEndKeywords.Contains(text, StringComparer.OrdinalIgnoreCase);
    public bool IsRelationBoundary(string text) => RelationBoundaries.Contains(text, StringComparer.OrdinalIgnoreCase);
    public bool IsSetOperator(string text) => SetOperators.Contains(text, StringComparer.OrdinalIgnoreCase);
}
