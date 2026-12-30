using System.Text.RegularExpressions;

namespace SqlWorkbench.DatabaseProviders.Oracle.QueryExecution.Plans;

internal static partial class OraclePlanStatistics
{
    [GeneratedRegex(
        """
        (?<comment>--[^\r\n]*|/\*[\s\S]*?\*/)
        | [nN]?[qQ]'(?:\[[\s\S]*?\]'|\{[\s\S]*?\}'|\([\s\S]*?\)'|<[\s\S]*?>'|(?<delimiter>[^\s'\[\{(<])[\s\S]*?\k<delimiter>')
        | '(?:''|[^'])*'
        | "(?:""|[^"])*"
        | (?<word>[A-Za-z_][A-Za-z0-9_$#]*)
        | (?<open>\()
        | (?<close>\))
        | [^\s]
        """,
        RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex Tokens();

    public static string AddHint(string sql, string marker)
    {
        int depth = 0;
        foreach (Match token in Tokens().Matches(sql))
        {
            if (token.Groups["comment"].Success)
            {
                continue;
            }
            if (token.Groups["open"].Success)
            {
                depth++;
            }
            else if (token.Groups["close"].Success)
            {
                depth--;
            }
            else if (depth == 0 && token.Groups["word"].Success &&
                token.Value.Equals("SELECT", StringComparison.OrdinalIgnoreCase))
            {
                int end = token.Index + token.Length;
                var remaining = sql.AsSpan(end);
                var trimmed = remaining.TrimStart();
                bool existingHint = trimmed.StartsWith("/*+");
                int insertion = existingHint ? end + remaining.Length - trimmed.Length + 3 : end;
                string hint = existingHint ? " GATHER_PLAN_STATISTICS " : " /*+ GATHER_PLAN_STATISTICS */";
                return marker + " " + sql.Insert(insertion, hint);
            }
        }
        throw new InvalidOperationException("Run with stats requires a SELECT query.");
    }
}
