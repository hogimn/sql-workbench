using System.Text.RegularExpressions;

namespace SqlWorkbench.QueryEditing.Oracle;

public static partial class OracleIdentifier
{
    private static readonly HashSet<string> OracleReservedIdentifiers = new(StringComparer.Ordinal)
    {
        "ACCESS", "ADD", "ALL", "ALTER", "AND", "ANY", "AS", "ASC", "AUDIT", "BETWEEN", "BY", "CHAR",
        "CHECK", "CLUSTER", "COLUMN", "COLUMN_VALUE", "COMMENT", "COMPRESS", "CONNECT", "CREATE", "CURRENT",
        "DATE", "DECIMAL", "DEFAULT", "DELETE", "DESC", "DISTINCT", "DROP", "ELSE", "EXCLUSIVE", "EXISTS",
        "FILE", "FLOAT", "FOR", "FROM", "GRANT", "GROUP", "HAVING", "IDENTIFIED", "IMMEDIATE", "IN", "INCREMENT",
        "INDEX", "INITIAL", "INSERT", "INTEGER", "INTERSECT", "INTO", "IS", "LEVEL", "LIKE", "LOCK", "LONG",
        "MAXEXTENTS", "MINUS", "MLSLABEL", "MODE", "MODIFY", "NESTED_TABLE_ID", "NOAUDIT", "NOCOMPRESS", "NOT",
        "NOWAIT", "NULL", "NUMBER", "OF", "OFFLINE", "ON", "ONLINE", "OPTION", "OR", "ORDER", "PCTFREE",
        "PRIOR", "PUBLIC", "RAW", "RENAME", "RESOURCE", "REVOKE", "ROW", "ROWID", "ROWNUM", "ROWS", "SELECT",
        "SESSION", "SET", "SHARE", "SIZE", "SMALLINT", "START", "SUCCESSFUL", "SYNONYM", "SYSDATE", "TABLE",
        "THEN", "TO", "TRIGGER", "UID", "UNION", "UNIQUE", "UPDATE", "USER", "VALIDATE", "VALUES", "VARCHAR",
        "VARCHAR2", "VIEW", "WHENEVER", "WHERE", "WITH"
    };

    public static string Format(string identifier)
    {
        bool simple = identifier.Length > 0 && identifier[0] is >= 'A' and <= 'Z' &&
            identifier.All(ch => ch is (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_' or '$' or '#');
        return simple && !OracleReservedIdentifiers.Contains(identifier) ? identifier : Quote(identifier);
    }

    private static string Quote(string identifier) => $"\"{identifier.Replace("\"", "\"\"")}\"";

    [GeneratedRegex("""^(?:[A-Za-z_][A-Za-z0-9_$#]*|"(?:""|[^"])*")$""")]
    private static partial Regex IdentifierPattern();

    internal static bool IsIdentifier(string text) => IdentifierPattern().IsMatch(text);

    internal static string ReadName(string value) => value.StartsWith('"')
        ? value[1..^1].Replace("\"\"", "\"")
        : value.ToUpperInvariant();
}
