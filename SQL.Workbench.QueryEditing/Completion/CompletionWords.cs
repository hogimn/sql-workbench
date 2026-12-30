namespace SqlWorkbench.QueryEditing.Completion;

internal static class CompletionWords
{
    public static IReadOnlyList<string> RelationBoundaries { get; } =
    [
        "WHERE", "JOIN", "INNER", "LEFT", "RIGHT", "FULL", "OUTER", "CROSS", "ON", "USING", "ORDER",
        "GROUP", "HAVING", "UNION", "INTERSECT", "OFFSET", "FETCH", "FOR", "SET", "VALUES", "WITH"
    ];
}
