using SqlWorkbench.QueryEditing;
using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.QueryEditing.Oracle;
using Xunit;

namespace SqlWorkbench.QueryEditingTests.Oracle;

public sealed class OracleQueryTextTests
{
    private static readonly string[] ExpectedBindNames = ["value", "limit"];

    [Fact]
    public void SelectAllQuotesOracleSchemaAndReservedTableName()
    {
        var table = new DatabaseObject("Sales", "SELECT", "TABLE");

        ISqlDialect dialect = new OracleDialect();
        Assert.Equal("SELECT * FROM \"Sales\".\"SELECT\"", dialect.SelectAll(table));
    }

    [Fact]
    public void BindNamesIgnoreQuotedTextCommentsAndCaseInsensitiveDuplicates()
    {
        const string sql = "SELECT :value, :VALUE, :limit, ':fake', q'[:other]' FROM dual /* :comment */";
        Assert.Equal(ExpectedBindNames, OracleQueryText.BindNames(sql));
    }

}
