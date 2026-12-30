using System.Text.RegularExpressions;

namespace SqlWorkbench.QueryEditing.Oracle;

internal static partial class OracleTokens
{
    [GeneratedRegex(
        """
        (?<comment>--[^\r\n]*|/\*[\s\S]*?\*/)
        | [nN]?[qQ]'(?:\[[\s\S]*?\]'|\{[\s\S]*?\}'|\([\s\S]*?\)'|<[\s\S]*?>'|(?<delimiter>[^\s'\[\{(<])[\s\S]*?\k<delimiter>')
        | '(?:''|[^'])*'
        | "(?:""|[^"])*"
        | (?<incomplete>[nN]?[qQ]'|/\*|['"])
        | (?<bind>:(?:[A-Za-z_][A-Za-z0-9_$#]*|[0-9]+))
        | [A-Za-z_][A-Za-z0-9_$#]*
        | [^\s]
        """,
        RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex Tokens();

    public static SqlToken[] Read(string sql) =>
    [
        .. Tokens().Matches(sql).Select(match => new SqlToken(
            match.Value, match.Index, match.Groups["comment"].Success,
            match.Groups["incomplete"].Success, match.Groups["bind"].Success,
            match.Value.Contains('\'') || match.Value.StartsWith('"'), match.Value == ";",
            match.Groups["incomplete"].Success || match.Value.StartsWith("--", StringComparison.Ordinal)))
    ];

    public static bool IsIdentifier(SqlToken[] tokens, int index) =>
        index >= 0 && index < tokens.Length && OracleIdentifier.IsIdentifier(tokens[index].Text);
}
