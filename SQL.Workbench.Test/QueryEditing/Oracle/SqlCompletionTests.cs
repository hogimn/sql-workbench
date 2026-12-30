using SqlWorkbench.QueryEditing;
using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.QueryEditing.Oracle;
using Xunit;

namespace SqlWorkbench.QueryEditingTests.Oracle;

public sealed class SqlCompletionTests
{
    [Fact]
    public void CompletionRecognizesSchemaQualifiedTablePosition()
    {
        const string sql = "select * from workbench_demo.act";
        var context = Assert.IsType<SqlCompletionContext>(OracleQueryText.CompletionContext(sql, sql.Length, null));

        Assert.True(context.ObjectPosition);
        Assert.Equal("WORKBENCH_DEMO", context.Qualifier);
        Assert.Equal("act", context.Prefix);
    }

    [Fact]
    public void CompletionResolvesTableAliasAtColumnPosition()
    {
        const string sql = "select a.event from workbench_demo.activity_log a";
        int caret = sql.IndexOf(" from", StringComparison.Ordinal);
        var context = Assert.IsType<SqlCompletionContext>(OracleQueryText.CompletionContext(sql, caret, null));

        Assert.False(context.ObjectPosition);
        Assert.Equal("A", context.Qualifier);
        Assert.Equal("event", context.Prefix);
        var source = Assert.Single(context.Sources);
        Assert.Equal("A", source.Alias);
        var table = Assert.IsType<DatabaseObject>(source.Table);
        Assert.Equal("WORKBENCH_DEMO", table.Schema);
        Assert.Equal("ACTIVITY_LOG", table.Name);
    }

    [Theory]
    [InlineData("with recent (event_id, created_at) as (select id, stamp from log) select r.ev| from recent r", "R", "EVENT_ID", "CREATED_AT")]
    [InlineData("select i.ev| from (select id as event_id, stamp as created_at from log) i", "I", "EVENT_ID", "CREATED_AT")]
    public void CompletionUsesProjectedColumns(string markedSql, string alias, string firstColumn, string secondColumn)
    {
        var context = CompletionAtMarker(markedSql);
        Assert.Equal(alias, context.Qualifier);
        Assert.Equal([firstColumn, secondColumn], Assert.Single(context.Sources).ProjectedColumns);
    }

    [Fact]
    public void CompletionKeepsInnerAndOuterAliasesInTheirOwnScopes()
    {
        var context = CompletionAtMarker(
            "select * from employees e where exists (select a.id from activity_log a where a.id = e.id|)");
        Assert.Equal("E", context.Qualifier);
        Assert.Contains(context.Sources, source => source.Alias == "A" && source.OuterLevels == 0);
        Assert.Contains(context.Sources, source => source.Alias == "E" && source.OuterLevels == 1);
    }

    [Fact]
    public void CompletionDistinguishesIdenticallyNamedColumnsByQualifier()
    {
        var context = CompletionAtMarker(
            "with a (id) as (select 1 from dual), b (id) as (select 2 from dual) select b.i| from a join b on a.id = b.id");
        Assert.Equal("B", context.Qualifier);
        Assert.Collection(context.Sources,
            source =>
            {
                Assert.Equal("A", source.Alias);
                Assert.Equal("ID", Assert.Single(source.ProjectedColumns));
            },
            source =>
            {
                Assert.Equal("B", source.Alias);
                Assert.Equal("ID", Assert.Single(source.ProjectedColumns));
            });
    }

    [Fact]
    public void CompletionFindsEarlierCommonTableInsideUnfinishedWithClause()
    {
        var context = CompletionAtMarker(
            "with recent (event_id) as (select id from log), next_events as (select r.ev| from recent r");

        Assert.Contains("RECENT", context.LocalObjects);
        Assert.Equal("R", context.Qualifier);
        Assert.Equal("EVENT_ID", Assert.Single(Assert.Single(context.Sources).ProjectedColumns));
    }

    [Fact]
    public void OracleSpecificCompletionWordsDoNotPreventThemBeingUsedAsAliases()
    {
        const string sql = "select apply. from employees apply";
        var context = Assert.IsType<SqlCompletionContext>(OracleQueryText.CompletionContext(sql, sql.IndexOf(" from", StringComparison.Ordinal), "DEMO"));

        Assert.Equal("APPLY", context.Qualifier);
        Assert.Equal("APPLY", Assert.Single(context.Sources).Alias);
    }

    [Fact]
    public void TreatsApplyAsAnOracleObjectName()
    {
        const string sql = "select a. from apply a";
        var context = Assert.IsType<SqlCompletionContext>(OracleQueryText.CompletionContext(sql, sql.IndexOf(" from", StringComparison.Ordinal), "DEMO"));

        Assert.Equal("APPLY", Assert.IsType<DatabaseObject>(Assert.Single(context.Sources).Table).Name);
    }

    [Fact]
    public void LimitsCompletionSourcesToTheOracleStatementAtTheCaret()
    {
        const string sql = "select a. from employees a; select d. from departments d";
        var context = Assert.IsType<SqlCompletionContext>(OracleQueryText.CompletionContext(sql, sql.LastIndexOf(" from", StringComparison.Ordinal), "DEMO"));

        Assert.Equal("D", context.Qualifier);
        Assert.Equal("DEPARTMENTS", Assert.IsType<DatabaseObject>(Assert.Single(context.Sources).Table).Name);
    }

    [Theory]
    [InlineData("select ':hidden|'")]
    [InlineData("select ':hidden|")]
    [InlineData("-- :hidden|")]
    public void DoesNotSuggestBindsInsideQuotedTextOrComments(string markedSql)
    {
        int caret = markedSql.IndexOf('|');
        string sql = markedSql.Remove(caret, 1);

        Assert.Null(OracleQueryText.CompletionContext(sql, caret, "DEMO"));
    }

    private static SqlCompletionContext CompletionAtMarker(string markedSql)
    {
        int caret = markedSql.IndexOf('|');
        return Assert.IsType<SqlCompletionContext>(OracleQueryText.CompletionContext(markedSql.Remove(caret, 1), caret, "DEMO"));
    }
}
