using SQL.Formatter;
using SQL.Formatter.Language;

namespace SqlWorkbench.QueryEditing;

public static class QueryFormatting
{
    public static string Format(string text) => SqlFormatter.Format(text);

    public static string Format(string text, Dialect dialect) => SqlFormatter.Of(dialect).Format(text);
}
