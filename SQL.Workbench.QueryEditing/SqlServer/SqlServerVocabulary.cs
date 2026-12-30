namespace SqlWorkbench.QueryEditing.SqlServer;

public static class SqlServerVocabulary
{
    private static readonly string[] DialectKeywords =
    [
        "APPLY", "BEGIN", "DECLARE", "EXCEPT", "EXEC", "GO", "OUTPUT", "RETURN", "TOP", "USE"
    ];

    public static IReadOnlyList<string> CompletionKeywords { get; } =
    [
        .. CommonVocabulary.CompletionKeywords, .. DialectKeywords, "CROSS APPLY", "OUTER APPLY"
    ];

    public static IReadOnlyList<string> CompletionFunctions { get; } =
    [
        .. CommonVocabulary.Functions, "CEILING", "CONVERT", "COUNT_BIG", "DATEADD", "DATEDIFF",
        "DATEPART", "DATENAME", "DAY", "EOMONTH", "GETDATE", "IIF", "ISNULL", "LEN", "NEWID", "STRING_AGG",
        "SUBSTRING", "SYSDATETIME", "YEAR"
    ];

    public static IReadOnlyList<string> CompletionExpressions { get; } =
        [.. CommonVocabulary.Expressions];

    public static IReadOnlyList<string> HighlightKeywords { get; } =
        [.. CommonVocabulary.Keywords, .. DialectKeywords];
}
