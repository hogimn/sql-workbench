using System.ComponentModel;
using System.Data;
using SqlWorkbench.Connections;
using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;
using SqlWorkbench.Results;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed class QueryResultsViewModelTests
{
    [Fact]
    public async Task ExecutionTransitionsNotifyResultBindings()
    {
        using var execution = new EditorExecutionState();
        var viewModel = new QueryResultsViewModel(execution) { IsConnected = true };
        var messages = new List<string>();
        viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(QueryResultsViewModel.EmptyResultMessage))
            {
                messages.Add(viewModel.EmptyResultMessage);
            }
        };

        await execution.RunAsync(_ => Task.CompletedTask);

        Assert.Equal(["Waiting for results…", "Run a query to see results."], messages);
    }

    [Fact]
    public void ScriptResultsKeepTheirOwnFilterAndSortState()
    {
        var viewModel = new QueryResultsViewModel(new EditorExecutionState());
        var first = viewModel.AddScriptResult(new QueryResult(CreateRows(("alpha", 10), ("beta", 2)), false, null), "select first");
        var second = viewModel.AddScriptResult(new QueryResult(CreateRows(("gamma", 3), ("delta", 1)), false, null), "select second");

        viewModel.SelectResult(first);
        viewModel.SetFilter("a");
        Assert.Equal(ListSortDirection.Ascending, viewModel.SortBy(1));
        Assert.Equal([2, 10], viewModel.VisibleRows.Select(row => row[1]).Cast<int>());
        Assert.Equal(ListSortDirection.Descending, viewModel.SortBy(1));
        Assert.Equal([10, 2], viewModel.VisibleRows.Select(row => row[1]).Cast<int>());

        viewModel.SelectResult(second);
        viewModel.SetFilter("delta");
        viewModel.SelectResult(first);

        Assert.Equal("a", viewModel.Filter);
        Assert.Equal([10, 2], viewModel.VisibleRows.Select(row => row[1]).Cast<int>());
        Assert.Equal(1, first.SortColumn);
        Assert.Equal(ListSortDirection.Descending, first.SortDirection);
    }

    [Fact]
    public void ClearDisposesEachScriptCursorOnceAndResetsResultState()
    {
        var viewModel = new QueryResultsViewModel(new EditorExecutionState());
        var cursors = Enumerable.Range(0, 11).Select(_ => new FakeCursor()).ToArray();
        QueryResultsViewModel.DisplayedResult? lastResult = null;
        for (int index = 0; index < cursors.Length; index++)
        {
            lastResult = viewModel.AddScriptResult(
                new QueryResult(CreateRows(("row", index)), false, null, cursors[index]), $"select {index}");
        }
        viewModel.SelectResult(lastResult);

        Assert.Equal(1, viewModel.DroppedScriptResults);
        Assert.Equal(1, cursors[0].DisposeCount);
        Assert.All(cursors.Skip(1), cursor => Assert.Equal(0, cursor.DisposeCount));

        viewModel.Clear();

        Assert.All(cursors, cursor => Assert.Equal(1, cursor.DisposeCount));
        Assert.Null(viewModel.ActiveResult);
        Assert.Empty(viewModel.ScriptResults);
        Assert.Empty(viewModel.VisibleRows);
        Assert.Equal(0, viewModel.DroppedScriptResults);
        Assert.Equal("", viewModel.ScriptResultSummary);
    }

    [Fact]
    public void AppendingRowsRefreshesOnlyTheSelectedResult()
    {
        var viewModel = new QueryResultsViewModel(new EditorExecutionState());
        var selected = viewModel.AddScriptResult(new QueryResult(CreateRows(("first", 1)), false, null), "select");
        var other = viewModel.AddScriptResult(new QueryResult(CreateRows(("other", 2)), false, null), "select other");
        viewModel.SelectResult(selected);
        using var nextPage = CreateRows(("second", 3));

        viewModel.AppendFetchedRows(selected, new QueryResult(nextPage, false, null));
        Assert.Equal(2, viewModel.VisibleRows.Count);

        using var otherPage = CreateRows(("hidden", 4));
        viewModel.AppendFetchedRows(other, new QueryResult(otherPage, false, null));
        Assert.Equal(2, viewModel.VisibleRows.Count);
        Assert.Equal(2, other.Table.Rows.Count);
    }

    private static DataTable CreateRows(params (string Name, int Value)[] rows)
    {
        var table = new DataTable();
        table.Columns.Add("Name", typeof(string));
        table.Columns.Add("Value", typeof(int));
        foreach (var (name, value) in rows)
        {
            table.Rows.Add(name, value);
        }
        return table;
    }

    private sealed class FakeCursor : IQueryCursor
    {
        public bool IsOpen { get; private set; } = true;
        public int DisposeCount { get; private set; }

        public Task<QueryResult> ReadPageAsync(bool fetchAll, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public void Dispose()
        {
            DisposeCount++;
            IsOpen = false;
        }
    }
}
