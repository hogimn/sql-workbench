using System.Data;
using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;
using Xunit;

namespace SqlWorkbench.DatabaseProvidersTests.QueryExecution;

public sealed class QueryResultReaderTests
{
    private static readonly int[] FirstPageValues = [1, 2];
    private static readonly int[] LastPageValues = [3];
    private static readonly int[] AllValues = [1, 2, 3];

    [Fact]
    public async Task ReadPageKeepsFullPagesAndClosesCursorAtEnd()
    {
        using var source = CreateRows(3);
        using var reader = source.CreateDataReader();
        var schema = QueryResultReader.CreateTable(reader);
        var cursor = new TestCursor();

        var first = await QueryResultReader.ReadPageAsync(reader, schema, cursor, 2, CancellationToken.None);
        Assert.Equal(FirstPageValues, ReadValues(first.Rows!));
        Assert.True(first.ReachedRowLimit);
        Assert.Same(cursor, first.Cursor);
        Assert.True(cursor.IsOpen);
        first.Rows!.Dispose();

        var last = await QueryResultReader.ReadPageAsync(reader, schema, cursor, 2, CancellationToken.None);
        Assert.Equal(LastPageValues, ReadValues(last.Rows!));
        Assert.False(last.ReachedRowLimit);
        Assert.Null(last.Cursor);
        Assert.False(cursor.IsOpen);
        last.Rows!.Dispose();
    }

    [Fact]
    public async Task ReadPageCancelsAndClosesCursorWhenReadingFails()
    {
        using var source = CreateRows(1);
        using var reader = source.CreateDataReader();
        var schema = QueryResultReader.CreateTable(reader);
        var cursor = new TestCursor();
        reader.Dispose();
        bool canceled = false;

        await Assert.ThrowsAsync<InvalidOperationException>(() => QueryResultReader.ReadPageAsync(
            reader, schema, cursor, 2, CancellationToken.None, cancel: () => canceled = true));

        Assert.True(canceled);
        Assert.False(cursor.IsOpen);
        schema.Dispose();
    }

    [Fact]
    public async Task ReadAllReturnsEveryRow()
    {
        using var source = CreateRows(3);
        using var reader = source.CreateDataReader();

        var values = await QueryResultReader.ReadAllAsync(reader, row => row.GetInt32(0));

        Assert.Equal(AllValues, values);
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    public async Task PlanRowsAreBoundedAndReaderIsExhausted(int limit, bool expectedTruncation)
    {
        using var source = CreateRows(3);
        using var reader = source.CreateDataReader();
        using var results = QueryResultReader.CreateTable(reader);

        bool truncated = await QueryResultReader.ReadRowsForPlanAsync(reader, results, limit, CancellationToken.None);

        Assert.Equal(expectedTruncation, truncated);
        Assert.Equal(AllValues.Take(limit), ReadValues(results));
        Assert.False(await reader.ReadAsync());
    }

    private static DataTable CreateRows(int count)
    {
        var table = new DataTable();
        table.Columns.Add("value", typeof(int));
        for (int value = 1; value <= count; value++)
        {
            table.Rows.Add(value);
        }
        return table;
    }

    private static int[] ReadValues(DataTable table) =>
        [.. table.Rows.Cast<DataRow>().Select(row => (int)row[0])];

    private sealed class TestCursor : IQueryCursor
    {
        public bool IsOpen { get; private set; } = true;

        public Task<QueryResult> ReadPageAsync(bool fetchAll, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public void Dispose() => IsOpen = false;
    }
}
