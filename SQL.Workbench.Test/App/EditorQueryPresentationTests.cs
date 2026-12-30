using System.Data;
using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;
using SqlWorkbench.Queries;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed class EditorQueryPresentationTests
{
    [Fact]
    public void DescribesFetchedRowsAndRowLimit()
    {
        var result = new QueryResult(CreateRows(2), true, null);

        string message = EditorQueryPresentation.DescribeResult(SqlOperation.Read, result, TimeSpan.FromSeconds(1), false);

        Assert.Contains("2 rows fetched", message);
        Assert.Contains("row limit reached", message);
    }

    [Fact]
    public void DescribesStatisticsFetchAsAllRowsFetched()
    {
        var result = new QueryResult(CreateRows(2), false, null);

        string message = EditorQueryPresentation.DescribeResult(SqlOperation.Read, result, TimeSpan.FromSeconds(1), true);

        Assert.Contains("2 rows fetched", message);
        Assert.Contains("all rows fetched", message);
        Assert.DoesNotContain("row limit reached", message);
    }

    [Fact]
    public void DescribesResultTruncatedDuringStatisticsCollection()
    {
        var result = new QueryResult(CreateRows(2), true, null);
        string message = EditorQueryPresentation.DescribeResult(SqlOperation.Read, result, TimeSpan.FromSeconds(1), true);

        Assert.Contains("grid limit reached", message);
        Assert.Contains("Run without statistics to export the full result", message);
    }

    [Theory]
    [InlineData(SqlOperation.Commit, "Committed.")]
    [InlineData(SqlOperation.Rollback, "Rolled back.")]
    [InlineData(SqlOperation.AccessControl, "Privileges updated.")]
    [InlineData(SqlOperation.SchemaDefinition, "DDL completed.")]
    public void DescribesTransactionAndSchemaOperations(SqlOperation operation, string expectedMessage)
    {
        string message = EditorQueryPresentation.DescribeResult(operation,
            new QueryResult(null, false, null), TimeSpan.Zero, false);

        Assert.Equal(expectedMessage, message);
    }

    [Fact]
    public void DescribesAffectedRowCount()
    {
        string message = EditorQueryPresentation.DescribeResult(SqlOperation.Write,
            new QueryResult(null, false, 12), TimeSpan.FromSeconds(1), false);

        Assert.Contains("12 rows affected", message);
    }

    private static DataTable CreateRows(int count)
    {
        var table = new DataTable();
        table.Columns.Add("Value", typeof(int));
        for (int value = 0; value < count; value++)
        {
            table.Rows.Add(value);
        }
        return table;
    }
}
