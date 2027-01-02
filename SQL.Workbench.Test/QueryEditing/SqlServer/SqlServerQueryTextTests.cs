using SqlWorkbench.QueryEditing;
using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.QueryEditing.Oracle;
using SqlWorkbench.QueryEditing.SqlServer;
using Xunit;

namespace SqlWorkbench.QueryEditingTests.SqlServer;

public sealed class SqlServerQueryTextTests
{
    [Theory]
    [InlineData("SELECT * FROM", true)]
    [InlineData("SELECT * FROM ", false)]
    public void OffersTableCompletionAtTheEndOfFrom(string sql, bool insertLeadingSpace)
    {
        var context = Assert.IsType<SqlCompletionContext>(SqlServerCompletion.GetContext(sql, sql.Length));

        Assert.True(context.ObjectPosition);
        Assert.Equal("", context.Prefix);
        Assert.Equal(sql.Length, context.Start);
        Assert.Equal(sql.Length, context.End);
        Assert.Equal(insertLeadingSpace, context.InsertLeadingSpace);
    }

    private static readonly string[] ExpectedBindNames = ["@external"];

    [Theory]
    [InlineData("SELECT * FROM dbo.items", true)]
    [InlineData("SELECT * INTO dbo.copy FROM dbo.items", false)]
    [InlineData("UPDATE dbo.items SET value = 1", false)]
    public void ExplainsOnlyOneSelectWithoutInto(string sql, bool expected)
    {
        var statement = SqlServerQueryText.SelectStatement(sql, 0, "");

        Assert.Equal(expected, new SqlServerDialect().CanExplain(statement));
    }

    [Fact]
    public void SelectsTheStatementAtTheCaretAndKeepsBracketedNames()
    {
        const string text = "SELECT 1; UPDATE [Sales].[Order; Details] SET [Count] = 2;";
        int caret = text.IndexOf("UPDATE", StringComparison.Ordinal);
        var selected = SqlServerQueryText.SelectStatement(text, caret, "");

        Assert.Equal(SqlOperation.Write, selected.Operation);
        Assert.Equal("UPDATE [Sales].[Order; Details] SET [Count] = 2;", selected.Text);
        ISqlDialect dialect = new SqlServerDialect();
        Assert.Equal("Sales.[Name]]]", dialect.FormatQualifiedName(new DatabaseObject("Sales", "Name]", "TABLE")));
    }

    [Fact]
    public void KeepsDeclaredVariablesInOneBatchAndFindsExternalParameters()
    {
        const string script = "DECLARE @local int = 1; SELECT @local + @external, @@SPID;\nGO\nSELECT 'GO';";
        var batches = SqlServerQueryText.SelectScript(script, "");

        Assert.Equal(2, batches.Count);
        Assert.Equal(ExpectedBindNames, SqlServerQueryText.BindNames(batches[0].Text));
        Assert.Equal("SELECT 'GO';", batches[1].Text);
        Assert.Throws<InvalidOperationException>(() => SqlServerQueryText.SelectScript("SELECT 1;\nGO 2", ""));
    }

    [Fact]
    public void SupportsManagedCommitAndRollbackAndRejectsAnEmbeddedTransaction()
    {
        Assert.Equal(SqlOperation.Commit, SqlServerQueryText.SelectStatement("COMMIT;", 0, "").Operation);
        Assert.Equal(SqlOperation.Rollback, SqlServerQueryText.SelectStatement("ROLLBACK;", 0, "").Operation);
        Assert.Throws<InvalidOperationException>(() => SqlServerQueryText.SelectScript("BEGIN TRAN; SELECT 1;", ""));
    }

    [Theory]
    [InlineData("CREATE TABLE example (id int)", SqlOperation.SchemaDefinition)]
    [InlineData("ALTER TABLE example ADD note nvarchar(20)", SqlOperation.SchemaDefinition)]
    [InlineData("DROP TABLE example", SqlOperation.SchemaDefinition)]
    [InlineData("TRUNCATE TABLE example", SqlOperation.SchemaDefinition)]
    [InlineData("GRANT SELECT ON dbo.example TO reader", SqlOperation.AccessControl)]
    [InlineData("DENY DELETE ON dbo.example TO reader", SqlOperation.AccessControl)]
    [InlineData("REVOKE SELECT ON dbo.example FROM reader", SqlOperation.AccessControl)]
    [InlineData("EXEC dbo.update_example", SqlOperation.Write)]
    public void ClassifiesDataDefinitionAndPermissionStatements(string sql, SqlOperation expectedOperation)
    {
        var statement = SqlServerQueryText.SelectStatement(sql, 0, "");

        Assert.Equal(expectedOperation, statement.Operation);
    }

    [Fact]
    public void CompletesASchemaQualifiedNameOutsideComments()
    {
        const string text = "SELECT * FROM dbo.ord";
        var context = Assert.IsType<SqlCompletionContext>(SqlServerCompletion.GetContext(text, text.Length));

        Assert.Equal("dbo", context.Qualifier);
        Assert.Equal("ord", context.Prefix);
        Assert.Null(SqlServerCompletion.GetContext("-- SELECT", 9));
    }

    [Fact]
    public void SuppressesCompletionInsideStringLiterals()
    {
        const string sql = "SELECT 'inside'";

        Assert.Null(SqlServerCompletion.GetContext(sql, sql.IndexOf("inside", StringComparison.Ordinal) + 3));
    }

    [Theory]
    [InlineData("SELECT e. FROM dbo.Employees AS e", "e", "dbo", "Employees")]
    [InlineData("SELECT [staff member]. FROM [Human Resources].[Employee List] AS [staff member]", "staff member", "Human Resources", "Employee List")]
    [InlineData("SELECT e. FROM Employees e", "e", "", "Employees")]
    public void ResolvesTheAliasBeforeAnIncompleteColumn(string sql, string alias, string schema, string table)
    {
        int caret = sql.IndexOf(" FROM ", StringComparison.Ordinal);
        var context = Assert.IsType<SqlCompletionContext>(SqlServerCompletion.GetContext(sql, caret));
        var source = Assert.Single(context.Sources);

        Assert.Equal(alias, context.Qualifier);
        Assert.Equal(alias, source.Alias);
        Assert.Equal(new DatabaseObject(schema, table, ""), source.Table);
    }

    [Fact]
    public void ResolvesProjectedColumnsFromACommonTableExpression()
    {
        const string sql = "WITH staff AS (SELECT EmployeeId FROM dbo.Employees) SELECT s. FROM staff AS s";
        int caret = sql.IndexOf("s. FROM", StringComparison.Ordinal) + 2;
        var context = Assert.IsType<SqlCompletionContext>(SqlServerCompletion.GetContext(sql, caret));

        Assert.Equal("s", context.Qualifier);
        Assert.Equal("EmployeeId", Assert.Single(Assert.Single(context.Sources).ProjectedColumns));
    }

    [Fact]
    public void SuggestsTsqlFunctionsAndExpressions()
    {
        var suggestions = new SqlServerDialect().ExpressionSuggestions().ToArray();

        Assert.Contains(suggestions, item =>
            item is { Text: "COUNT", Insertion: "COUNT()", Detail: "SQL Server function", CaretFromEnd: 1 });
        Assert.Contains(suggestions, item =>
            item is { Text: "CURRENT_TIMESTAMP", Detail: "SQL Server expression" });
    }

    [Fact]
    public void SharesCommonKeywordsAndKeepsDialectKeywordsSeparate()
    {
        var oracle = new OracleDialect();
        var sqlServer = new SqlServerDialect();

        Assert.All(CommonVocabulary.CompletionKeywords, keyword =>
        {
            Assert.Contains(keyword, oracle.CompletionKeywords);
            Assert.Contains(keyword, sqlServer.CompletionKeywords);
        });
        Assert.All(CommonVocabulary.Functions, function =>
        {
            Assert.Contains(oracle.ExpressionSuggestions(), item => item.Text == function);
            Assert.Contains(sqlServer.ExpressionSuggestions(), item => item.Text == function);
        });
        Assert.All(CommonVocabulary.Expressions, expression =>
        {
            Assert.Contains(oracle.ExpressionSuggestions(), item => item.Text == expression);
            Assert.Contains(sqlServer.ExpressionSuggestions(), item => item.Text == expression);
        });
        Assert.Contains("CONNECT", oracle.HighlightKeywords);
        Assert.Contains("GO", sqlServer.HighlightKeywords);
        Assert.Contains("LEFT", sqlServer.HighlightKeywords);
        Assert.DoesNotContain("LEFT JOIN", sqlServer.HighlightKeywords);
        Assert.DoesNotContain("CONNECT", sqlServer.HighlightKeywords);
        Assert.DoesNotContain("GO", oracle.HighlightKeywords);
        Assert.Contains("MINUS", oracle.CompletionKeywords);
        Assert.Contains("EXCEPT", sqlServer.CompletionKeywords);
        Assert.DoesNotContain("MINUS", sqlServer.CompletionKeywords);
        Assert.DoesNotContain("EXCEPT", oracle.CompletionKeywords);
        Assert.Equal(oracle.CompletionKeywords.Count,
            oracle.CompletionKeywords.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(sqlServer.CompletionKeywords.Count,
            sqlServer.CompletionKeywords.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void SharesCompletionContextForAliasesAndKeepsOracleWordsAvailableAsSqlServerAliases()
    {
        const string sql = "SELECT connect. FROM dbo.Employees AS connect";
        var context = Assert.IsType<SqlCompletionContext>(SqlServerCompletion.GetContext(sql, sql.IndexOf(" FROM", StringComparison.Ordinal)));

        Assert.Equal("connect", context.Qualifier);
        Assert.Equal("connect", Assert.Single(context.Sources).Alias);
    }

    [Fact]
    public void UsesTheCurrentSqlServerSetOperatorBranchForCompletion()
    {
        const string sql = "SELECT first. FROM dbo.FirstTable first EXCEPT SELECT second. FROM dbo.SecondTable second";
        int caret = sql.LastIndexOf(" FROM", StringComparison.Ordinal);
        var context = Assert.IsType<SqlCompletionContext>(SqlServerCompletion.GetContext(sql, caret));

        Assert.Equal("second", context.Qualifier);
        Assert.Equal("SecondTable", Assert.IsType<DatabaseObject>(Assert.Single(context.Sources).Table).Name);
    }

    [Fact]
    public void ReadsTheSourceAfterApplyAsPartOfTheCurrentQuery()
    {
        const string sql = "SELECT b. FROM dbo.FirstTable a CROSS APPLY (SELECT a.Id AS Id) AS b";
        var context = Assert.IsType<SqlCompletionContext>(
            SqlServerCompletion.GetContext(sql, sql.IndexOf(" FROM", StringComparison.Ordinal)));

        Assert.Equal("b", context.Qualifier);
        Assert.Contains(context.Sources, source => source.Alias == "a");
        Assert.Equal("Id", Assert.Single(context.Sources.Single(source => source.Alias == "b").ProjectedColumns));
    }

    [Fact]
    public void LimitsCompletionSourcesToTheSqlServerBatchAtTheCaret()
    {
        const string sql = "SELECT a. FROM dbo.FirstTable a;\nGO\nSELECT b. FROM dbo.SecondTable b";
        var context = Assert.IsType<SqlCompletionContext>(
            SqlServerCompletion.GetContext(sql, sql.LastIndexOf(" FROM", StringComparison.Ordinal)));

        Assert.Equal("b", context.Qualifier);
        Assert.Equal("SecondTable", Assert.IsType<DatabaseObject>(Assert.Single(context.Sources).Table).Name);
    }

    [Fact]
    public void UsesTheConfiguredDefaultSchemaForUnqualifiedTables()
    {
        const string sql = "SELECT e. FROM Employees e";
        var context = Assert.IsType<SqlCompletionContext>(
            new SqlServerDialect().GetCompletionContext(sql, sql.IndexOf(" FROM", StringComparison.Ordinal), "sales"));

        Assert.Equal("sales", Assert.IsType<DatabaseObject>(Assert.Single(context.Sources).Table).Schema);
    }

    [Fact]
    public void FormatsUnqualifiedNamesThroughTheSharedDialectContract()
    {
        var item = new DatabaseObject("", "Employees", "TABLE");
        ISqlDialect oracle = new OracleDialect();
        ISqlDialect sqlServer = new SqlServerDialect();

        Assert.Equal("\"Employees\"", oracle.FormatQualifiedName(item));
        Assert.Equal("Employees", sqlServer.FormatQualifiedName(item));
    }

    [Fact]
    public void FindsSqlServerTablesThroughJoinsAndExcludesCteNames()
    {
        const string sql = """
            WITH active_orders AS (
                SELECT o.OrderId, i.Name
                FROM sales.orders AS o
                JOIN dbo.items AS i ON i.ItemId = o.ItemId
            )
            SELECT a.OrderId
            FROM active_orders AS a
            JOIN [Reporting].[monthly sales] AS r ON r.OrderId = a.OrderId
            """;

        Assert.Equal(
            [new SqlObjectReference("orders", "sales"), new SqlObjectReference("items", "dbo"),
                new SqlObjectReference("monthly sales", "Reporting")],
            SqlServerQueryText.FindObjectReferences(sql));
    }
}
