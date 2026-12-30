namespace SqlWorkbench.QueryEditing.Oracle;

public static class OracleVocabulary
{
    private static readonly string[] HighlightOnlyKeywords =
    [
        "BEGIN", "COMMENT", "CONNECT", "DECLARE", "MATERIALIZED", "MINUS", "MODEL", "NATURAL", "PRIOR",
        "RENAME", "RETURNING", "SAMPLE", "START"
    ];

    private static readonly string[] HighlightedExpressions =
    [
        "ROWNUM", "LEVEL",
    ];

    public static IReadOnlyList<string> CompletionKeywords { get; } =
    [
        .. CommonVocabulary.CompletionKeywords, "CONNECT BY", "FETCH FIRST", "MINUS", "START WITH",
        "MATERIALIZED VIEW", "NATURAL JOIN", "RETURNING"
    ];

    public static IReadOnlyList<string> HighlightKeywords { get; } =
        [.. CommonVocabulary.Keywords, .. HighlightOnlyKeywords, .. HighlightedExpressions];

    public static IReadOnlyList<string> CompletionExpressions { get; } =
        [.. CommonVocabulary.Expressions, "ROWID", .. HighlightedExpressions, "SYSDATE", "SYSTIMESTAMP"];

    public static IReadOnlyList<string> CompletionFunctions { get; } =
    [
        .. CommonVocabulary.Functions,
        "ADD_MONTHS", "CEIL", "DECODE", "EXTRACT", "GREATEST", "INSTR", "JSON_OBJECT", "JSON_VALUE", "LEAST",
        "LENGTH", "LISTAGG", "LPAD", "MOD", "MONTHS_BETWEEN", "NVL", "NVL2", "REGEXP_LIKE", "REGEXP_REPLACE",
        "RPAD", "SUBSTR", "TO_CHAR", "TO_DATE", "TO_NUMBER", "TO_TIMESTAMP", "TRUNC"
    ];
}
