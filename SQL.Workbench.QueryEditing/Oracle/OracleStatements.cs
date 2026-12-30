using SqlWorkbench.DatabaseProviders.Contracts;

namespace SqlWorkbench.QueryEditing.Oracle;

internal static class OracleStatements
{
    public static SqlStatement SelectStatement(string text, int caret, string selection)
    {
        bool hasSelection = !string.IsNullOrWhiteSpace(selection);
        if (hasSelection)
        {
            text = selection;
            caret = 0;
        }

        var statements = ReadStatements(text);
        if (hasSelection && statements.Count > 1)
        {
            throw new InvalidOperationException("Select one SQL statement to execute.");
        }

        if (!hasSelection && statements.Any(item => RequiresExplicitSelection(item.Tokens)))
        {
            throw new InvalidOperationException("Select a single SQL statement when the editor contains PL/SQL or unsupported CREATE statements.");
        }

        var statementAtCaret = statements.LastOrDefault(statement => statement.Start <= caret, statements[0]);
        return ValidateStatement(text, statementAtCaret);
    }

    public static IReadOnlyList<SqlStatement> SelectScript(string text, string selection)
    {
        string source = string.IsNullOrWhiteSpace(selection) ? text : selection;
        var statements = ReadStatements(source);
        var script = new List<SqlStatement>(statements.Count);
        for (int i = 0; i < statements.Count; i++)
        {
            try
            {
                script.Add(ValidateStatement(source, statements[i]));
            }
            catch (InvalidOperationException error)
            {
                throw new InvalidOperationException($"Statement {i + 1}: {error.Message}");
            }
        }
        return script;
    }

    private static List<StatementTokens> ReadStatements(string text)
    {
        var statements = new List<StatementTokens>();
        var currentTokens = new List<SqlToken>();
        foreach (var token in OracleTokens.Read(text))
        {
            if (token.IsComment)
            {
                continue;
            }

            if (token.Text != ";")
            {
                currentTokens.Add(token);
                continue;
            }

            if (currentTokens.Count > 0)
            {
                statements.Add(new StatementTokens(token.Index, currentTokens));
                currentTokens = [];
            }
        }

        if (currentTokens.Count > 0)
        {
            statements.Add(new StatementTokens(text.Length, currentTokens));
        }

        if (statements.Count == 0)
        {
            throw new InvalidOperationException("Enter a SQL statement first.");
        }
        if (statements.Any(item => item.Tokens.Any(token => token.IsIncomplete)))
        {
            throw new InvalidOperationException("Finish the quoted text or comment before running this statement.");
        }

        return statements;
    }

    private static bool RequiresExplicitSelection(List<SqlToken> tokens)
    {
        string verb = tokens[0].Text.ToUpperInvariant();
        if (verb is not ("BEGIN" or "DECLARE" or "WITH" or "CREATE"))
        {
            return false;
        }

        string[] words = [.. tokens.Select(token => token.Text.ToUpperInvariant())];
        return verb is "BEGIN" or "DECLARE" || HasInlinePlSql(words) ||
            verb == "CREATE" && !IsSchemaDefinition(words);
    }

    private static bool HasInlinePlSql(string[] words) =>
        words.Contains("WITH") && words.Any(word => word is "FUNCTION" or "PROCEDURE");

    private static SqlStatement ValidateStatement(string text, StatementTokens statement)
    {
        string[] words = [.. statement.Tokens.Select(token => token.Text.ToUpperInvariant())];
        SqlOperation operation = words[0] switch
        {
            "SELECT" or "WITH" => SqlOperation.Read,
            "INSERT" or "UPDATE" or "DELETE" or "MERGE" => SqlOperation.Write,
            "COMMIT" => SqlOperation.Commit,
            "ROLLBACK" => SqlOperation.Rollback,
            "GRANT" or "REVOKE" => SqlOperation.AccessControl,
            _ when IsSchemaDefinition(words) => SqlOperation.SchemaDefinition,
            _ => throw new InvalidOperationException("Use a supported query, data change, transaction, privilege or schema definition statement.")
        };
        if (operation is SqlOperation.Commit or SqlOperation.Rollback && words.Length != 1 && words is not [_, "WORK"])
        {
            throw new InvalidOperationException("Use COMMIT or ROLLBACK, with optional WORK.");
        }
        if ((words[0] == "WITH" || operation == SqlOperation.SchemaDefinition) && HasInlinePlSql(words))
        {
            throw new InvalidOperationException("Inline PL/SQL declarations are unavailable in this release.");
        }
        if (words.Zip(words.Skip(1)).Any(pair => pair is ("FOR", "UPDATE")))
        {
            throw new InvalidOperationException("SELECT FOR UPDATE is unavailable in this release.");
        }

        return new SqlStatement(text[statement.Start..statement.End].TrimEnd(), operation);
    }

    private static bool IsSchemaDefinition(string[] words) => words switch
    {
        ["CREATE" or "ALTER" or "DROP", .. var objectWords] => IsSchemaObject(objectWords is ["OR", "REPLACE", ..] ? objectWords[2..] : objectWords),
        ["TRUNCATE", "TABLE", ..] or ["COMMENT", "ON", "TABLE" or "COLUMN", ..] or ["RENAME", ..] => true,
        _ => false
    };

    private static bool IsSchemaObject(string[] words) => words switch
    {
        ["TABLE" or "VIEW" or "INDEX" or "SEQUENCE" or "SYNONYM", ..] or
        ["MATERIALIZED", "VIEW", ..] or ["UNIQUE" or "BITMAP", "INDEX", ..] or
        ["GLOBAL" or "PRIVATE", "TEMPORARY", "TABLE", ..] or ["PUBLIC", "SYNONYM", ..] => true,
        _ => false
    };

    private sealed record StatementTokens(int End, List<SqlToken> Tokens)
    {
        public int Start => Tokens[0].Index;
    }
}
