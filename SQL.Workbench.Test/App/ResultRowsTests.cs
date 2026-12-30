using SqlWorkbench.Results;
using System.ComponentModel;
using System.Data;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed class ResultRowsTests
{
    private static readonly int[] ExpectedFilteredIds = [2, 12];

    [Fact]
    public void FilterMatchesAcrossColumnsAndSortsNumbersNumerically()
    {
        using var rows = new DataTable();
        rows.Columns.Add("ID", typeof(int));
        rows.Columns.Add("LABEL", typeof(string));
        rows.Rows.Add(12, "EXPORT");
        rows.Rows.Add(2, "export from cache");
        rows.Rows.Add(1, "IMPORT");

        var result = ResultRows.Query(rows.DefaultView, "  eXport  ", 0, ListSortDirection.Ascending);

        Assert.Equal(ExpectedFilteredIds, result.Select(row => (int)row[0]));
        Assert.Equal(3, rows.Rows.Count);
    }

    [Theory]
    [InlineData(ListSortDirection.Ascending, 1, 2, 3)]
    [InlineData(ListSortDirection.Descending, 3, 2, 1)]
    public void SortHandlesNullAndTextValues(ListSortDirection direction, int first, int second, int third)
    {
        using var rows = new DataTable();
        rows.Columns.Add("ID", typeof(int));
        rows.Columns.Add("LABEL", typeof(string));
        rows.Rows.Add(3, "beta");
        rows.Rows.Add(1, DBNull.Value);
        rows.Rows.Add(2, "Alpha");

        var result = ResultRows.Query(rows.DefaultView, "", 1, direction);

        Assert.Equal([first, second, third], result.Select(row => (int)row[0]));
    }
}
