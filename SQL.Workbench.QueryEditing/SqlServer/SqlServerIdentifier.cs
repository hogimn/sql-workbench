using System.Text.RegularExpressions;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace SqlWorkbench.QueryEditing.SqlServer;

public static partial class SqlServerIdentifier
{
    public static string Format(string name)
    {
        using var input = new StringReader(name);
        var tokens = new TSql160Parser(initialQuotedIdentifiers: true).GetTokenStream(input, out var errors);
        return errors.Count == 0 &&
            tokens is [{ TokenType: TSqlTokenType.Identifier, Text: var identifier }, { TokenType: TSqlTokenType.EndOfFile }] &&
            identifier == name
            ? name
            : $"[{name.Replace("]", "]]", StringComparison.Ordinal)}]";
    }

    [GeneratedRegex("""^(?:[\p{L}_#][\p{L}\p{N}_@#$]*|\[(?:\]\]|[^\]])*\]|"(?:""|[^"])*")$""")]
    private static partial Regex IdentifierPattern();

    internal static bool IsIdentifier(string text) => IdentifierPattern().IsMatch(text);

    internal static string ReadName(string name) => name[0] switch
    {
        '[' => name[1..^1].Replace("]]", "]", StringComparison.Ordinal),
        '"' => name[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal),
        _ => name
    };
}
