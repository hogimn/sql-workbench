namespace SqlWorkbench.QueryEditing;

public static class CommonVocabulary
{
    public static IReadOnlyList<string> Keywords { get; } =
    [
        "SELECT", "FROM", "WHERE", "AS", "JOIN", "ON", "AND", "OR", "HAVING", "DISTINCT", "WITH",
        "CASE", "WHEN", "THEN", "ELSE", "END", "NULL", "IN", "LIKE", "BETWEEN", "EXISTS", "UPDATE", "SET",
        "INNER", "LEFT", "RIGHT", "FULL", "OUTER", "CROSS", "GROUP", "BY", "ORDER", "ASC", "DESC",
        "OFFSET", "FETCH", "FIRST", "NEXT", "ROWS", "ONLY", "NOT", "IS", "UNION", "ALL", "INTERSECT",
        "INSERT", "INTO", "VALUES", "DELETE", "MERGE", "USING", "CREATE", "ALTER", "DROP", "TRUNCATE",
        "TABLE", "VIEW", "INDEX", "SEQUENCE", "SYNONYM", "COMMIT", "ROLLBACK", "GRANT", "REVOKE", "OVER",
        "PARTITION", "PIVOT", "UNPIVOT"
    ];

    public static IReadOnlyList<string> CompletionKeywords { get; } =
    [
        .. Keywords, "INNER JOIN", "LEFT JOIN", "CROSS JOIN", "GROUP BY", "ORDER BY", "UNION ALL", "INSERT INTO",
        "DELETE FROM"
    ];

    public static IReadOnlyList<string> Functions { get; } =
    [
        "ABS", "AVG", "CAST", "COALESCE", "CONCAT", "COUNT", "FLOOR", "LOWER", "MAX", "MIN", "NULLIF", "REPLACE",
        "ROUND", "ROW_NUMBER", "SUM", "TRIM", "UPPER"
    ];

    public static IReadOnlyList<string> Expressions { get; } = ["CURRENT_TIMESTAMP"];
}
