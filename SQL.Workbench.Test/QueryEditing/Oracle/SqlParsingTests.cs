using SqlWorkbench.QueryEditing;
using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.QueryEditing.Oracle;
using Xunit;

namespace SqlWorkbench.QueryEditingTests.Oracle;

public sealed class SqlParsingTests
{
    [Theory]
    [InlineData("select ';' from dual; rollback;")]
    [InlineData("select 'it''s;fine' from dual; rollback;")]
    [InlineData("select q'[a;b]' from dual; rollback;")]
    [InlineData("select q'!a;b!' from dual; rollback;")]
    [InlineData("select /* ; rollback; */ 1 from dual; rollback;")]
    [InlineData("select 1 -- ; rollback;\nfrom dual; rollback;")]
    [InlineData("select 1 as \"a;b\" from dual; rollback;")]
    public void SeparatorsInsideLiteralsIdentifiersAndCommentsDoNotSplitStatements(string sql)
    {
        Assert.Collection(OracleQueryText.SelectScript(sql, ""),
            statement => Assert.Equal(SqlOperation.Read, statement.Operation),
            statement => Assert.Equal(SqlOperation.Rollback, statement.Operation));
    }

    [Theory]
    [InlineData("select 'unfinished from dual;")]
    [InlineData("select 1 /* unfinished")]
    [InlineData("select 1 from dual for update;")]
    [InlineData("rollback to savepoint retained;")]
    [InlineData("lock table employees in exclusive mode;")]
    public void InteractiveExecutionRejectsIncompleteOrUnsupportedStatements(string sql)
    {
        Assert.Throws<InvalidOperationException>(() => OracleQueryText.SelectStatement(sql, 0, ""));
    }

    [Theory]
    [InlineData("CREATE TABLE example (id NUMBER)")]
    [InlineData("CREATE OR REPLACE VIEW example AS SELECT 1 id FROM dual")]
    [InlineData("CREATE UNIQUE INDEX ix ON example (id)")]
    [InlineData("ALTER TABLE example ADD note VARCHAR2(20)")]
    [InlineData("DROP TABLE example")]
    [InlineData("TRUNCATE TABLE example")]
    [InlineData("COMMENT ON COLUMN example.id IS 'Identifier'")]
    [InlineData("RENAME example TO renamed")]
    public void SchemaDefinitionCanRunAtTheCaretAndInScripts(string ddl)
    {
        string script = ddl + "; SELECT 1 FROM dual;";
        Assert.Equal(new SqlStatement(ddl, SqlOperation.SchemaDefinition), OracleQueryText.SelectStatement(script, 0, ""));
        Assert.Equal(SqlOperation.SchemaDefinition, OracleQueryText.SelectScript(script, "")[0].Operation);
    }

    [Theory]
    [InlineData("CREATE OR REPLACE PROCEDURE p AS BEGIN NULL; END;")]
    [InlineData("ALTER SYSTEM SET open_cursors = 500;")]
    [InlineData("CREATE USER example IDENTIFIED BY placeholder;")]
    public void UnsupportedAdministrativeAndProceduralStatementsStayBlocked(string sql) =>
        Assert.Throws<InvalidOperationException>(() => OracleQueryText.SelectScript(sql, ""));

    [Fact]
    public void CaretCannotRunASubstatementInsideDdlWithInlinePlSql()
    {
        const string sql = "CREATE TABLE example AS WITH FUNCTION f RETURN NUMBER IS BEGIN RETURN 1; END; SELECT f() FROM dual;";
        int caret = sql.IndexOf("SELECT", StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => OracleQueryText.SelectStatement(sql, caret, ""));
        Assert.Throws<InvalidOperationException>(() => OracleQueryText.SelectScript(sql, ""));
    }

    [Fact]
    public void ScriptValidationReportsTheInvalidStatementNumber()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            OracleQueryText.SelectScript("select 1 from dual; savepoint ignored; rollback;", ""));
        Assert.StartsWith("Statement 2:", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void StatementSelectionRecognizesBoundariesAndPrivilegeCommands()
    {
        const string privileges = "GRANT SELECT ON example TO reader; REVOKE SELECT ON example FROM reader;";
        var privilegeStatements = OracleQueryText.SelectScript(privileges, "");
        Assert.True(privilegeStatements is [{ Operation: SqlOperation.AccessControl }, { Operation: SqlOperation.AccessControl }],
            "GRANT and REVOKE are classified as privilege changes in scripts.");
        Assert.True(OracleQueryText.SelectStatement(privileges, 0, "").Text == "GRANT SELECT ON example TO reader",
            "The selected GRANT is sent without the client terminator.");

        const string sql = "UPDATE example SET value = 1;\n\nROLLBACK;";
        int terminator = sql.IndexOf(';');
        int rollback = sql.IndexOf("ROLLBACK", StringComparison.Ordinal);
        Assert.True(OracleQueryText.SelectStatement(sql, terminator + 1, "").Operation == SqlOperation.Write, "Whitespace belongs to the preceding SQL.");
        Assert.True(OracleQueryText.SelectStatement(sql, rollback, "").Operation == SqlOperation.Rollback, "The first token starts the next statement.");
        Assert.True(OracleQueryText.SelectStatement(sql, 0, "COMMIT;").Operation == SqlOperation.Commit, "An explicit selection takes precedence.");
    }
}
