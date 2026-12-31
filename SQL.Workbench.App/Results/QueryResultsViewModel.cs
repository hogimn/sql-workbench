using System.ComponentModel;
using System.Data;
using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;
using SqlWorkbench.Mvvm;

namespace SqlWorkbench.Results;

internal sealed class QueryResultsViewModel : ViewModelBase
{
    private const int ScriptResultLimit = 10;
    private readonly EditorExecutionState executionState;
    private readonly List<DisplayedResult> scriptResults = [];
    private int? sortColumn;
    private ListSortDirection sortDirection = ListSortDirection.Ascending;
    private bool isConnected;
    private bool diffMode;
    private bool compareAbove;
    private bool changedColumnsOnly = true;
    private string feedback = "";

    public DisplayedResult? ActiveResult { get; private set; }
    public DataTable? Table => ActiveResult?.Table;
    public IReadOnlyList<DataRowView> VisibleRows { get; private set; } = [];
    public ResultRows.Order? DiffRowOrder { get; private set; }
    public bool CompareAbove
    {
        get => compareAbove;
        set => Set(ref compareAbove, value);
    }
    public IReadOnlySet<int>? DiffColumnOrdinals { get; private set; }
    public bool DiffMode
    {
        get => diffMode;
        set
        {
            if (Set(ref diffMode, value))
            {
                RefreshDiffRows();
            }
        }
    }
    public bool ChangedColumnsOnly
    {
        get => changedColumnsOnly;
        set
        {
            if (Set(ref changedColumnsOnly, value))
            {
                RefreshDiffColumns();
            }
        }
    }
    public IReadOnlyList<DisplayedResult> ScriptResults => scriptResults;
    public int DroppedScriptResults { get; private set; }
    public bool IsConnected
    {
        get => isConnected;
        set
        {
            if (Set(ref isConnected, value))
            {
                RefreshExecutionState();
            }
        }
    }
    public string Feedback
    {
        get => feedback;
        set
        {
            if (Set(ref feedback, value))
            {
                RefreshEmptyResult();
            }
        }
    }
    public string Filter
    {
        get => ActiveResult?.Filter ?? "";
        set => SetFilter(value);
    }
    public bool HasResult => Table != null;
    public bool HasNoResult => !HasResult;
    public string FetchNextLabel => $"Fetch next {QueryResult.PageSize}";
    public bool CanFetchNext => ActiveResult?.CanFetchNext == true
        && executionState.Session != null
        && !executionState.IsBusy;
    public bool CanExport => VisibleRows.Count > 0 && !executionState.IsBusy;
    public bool CanEditFilter => Table != null && !executionState.IsRunning;
    public bool HasFilter => Filter.Length > 0;
    public string EmptyResultMessage => executionState.IsRunning ? "Waiting for results…" :
        !IsConnected ? "Connect this tab to run SQL." :
        Feedback.Length == 0 ? "Run a query to see results." : "No result set to display.";
    public string ResultCount => Table == null ? "" : $"{VisibleRows.Count:N0} of {Table.Rows.Count:N0} shown" +
        (ActiveResult?.CanFetchNext == true ? " · more may be available" : "");
    public string ScriptResultSummary => ScriptResults.Count == 0 ? "" :
        $" · {ScriptResults.Count} result tabs" +
        (DroppedScriptResults > 0 ? $" · {DroppedScriptResults} older results discarded" : "");

    public QueryResultsViewModel(EditorExecutionState executionState)
    {
        this.executionState = executionState;
        executionState.Changed += RefreshExecutionState;
    }

    public void Clear()
    {
        var cursors = new HashSet<IQueryCursor>(ReferenceEqualityComparer.Instance);
        if (ActiveResult?.Cursor is { } activeCursor)
        {
            cursors.Add(activeCursor);
        }
        foreach (var result in scriptResults)
        {
            if (result.Cursor is { } cursor)
            {
                cursors.Add(cursor);
            }
        }
        foreach (var cursor in cursors)
        {
            cursor.Dispose();
        }

        scriptResults.Clear();
        DroppedScriptResults = 0;
        ActiveResult = null;
        sortColumn = null;
        sortDirection = ListSortDirection.Ascending;
        RefreshResult();
    }

    public void ShowQueryResult(QueryResult query, string sql)
    {
        ArgumentNullException.ThrowIfNull(query.Rows);
        Clear();
        ActiveResult = new DisplayedResult(query.Rows, sql, query.Cursor);
        RefreshResult();
    }

    public DisplayedResult AddScriptResult(QueryResult query, string sql)
    {
        ArgumentNullException.ThrowIfNull(query.Rows);
        var result = new DisplayedResult(query.Rows, sql, query.Cursor);
        scriptResults.Add(result);
        if (scriptResults.Count > ScriptResultLimit)
        {
            scriptResults[0].Cursor?.Dispose();
            scriptResults.RemoveAt(0);
            DroppedScriptResults++;
        }
        return result;
    }

    public void SelectResult(DisplayedResult? result)
    {
        SaveActiveViewState();
        ActiveResult = result;
        sortColumn = result?.SortColumn;
        sortDirection = result?.SortDirection ?? ListSortDirection.Ascending;
        RefreshResult();
    }

    public void SetFilter(string filter)
    {
        if (ActiveResult is { } result && result.Filter != filter)
        {
            result.Filter = filter;
            RefreshVisibleRows();
            Raise(nameof(Filter));
            Raise(nameof(HasFilter));
        }
    }

    public ListSortDirection SortBy(int column)
    {
        sortDirection = sortColumn == column && sortDirection == ListSortDirection.Ascending
            ? ListSortDirection.Descending
            : ListSortDirection.Ascending;
        sortColumn = column;
        SaveActiveViewState();
        RefreshVisibleRows();
        return sortDirection;
    }

    public void AppendFetchedRows(DisplayedResult target, QueryResult query, bool refresh = true)
    {
        using var next = query.Rows ?? throw new InvalidOperationException("The database returned no rows.");
        foreach (DataRow row in next.Rows)
        {
            target.Table.Rows.Add(row.ItemArray);
        }
        if (refresh && target == ActiveResult)
        {
            RefreshVisibleRows();
        }
    }

    public void RefreshDisplayedRows(DisplayedResult target)
    {
        if (target == ActiveResult)
        {
            RefreshVisibleRows();
        }
    }

    private void SaveActiveViewState()
    {
        if (ActiveResult is { } result)
        {
            result.SortColumn = sortColumn;
            result.SortDirection = sortDirection;
        }
    }

    private void RefreshVisibleRows()
    {
        VisibleRows = Table == null
            ? []
            : ResultRows.Query(Table.DefaultView, Filter, sortColumn, sortDirection);
        RefreshDiffRows();
        Raise(nameof(VisibleRows));
        RefreshControls();
    }

    private void RefreshDiffRows()
    {
        DiffRowOrder = DiffMode ? new ResultRows.Order(VisibleRows) : null;
        Raise(nameof(DiffRowOrder));
        RefreshDiffColumns();
    }

    private void RefreshDiffColumns()
    {
        DiffColumnOrdinals = DiffMode && ChangedColumnsOnly && Table is { } table
            ? ResultRows.FindDiffColumns(VisibleRows, table.Columns.Count)
            : null;
        Raise(nameof(DiffColumnOrdinals));
    }

    private void RefreshResult()
    {
        RefreshVisibleRows();
        Raise(nameof(Filter));
        Raise(nameof(HasFilter));
        Raise(nameof(HasResult));
        Raise(nameof(HasNoResult));
        RefreshEmptyResult();
    }

    private void RefreshExecutionState()
    {
        RefreshControls();
        RefreshEmptyResult();
    }

    private void RefreshControls()
    {
        Raise(nameof(CanFetchNext));
        Raise(nameof(CanExport));
        Raise(nameof(CanEditFilter));
        Raise(nameof(ResultCount));
    }

    private void RefreshEmptyResult() => Raise(nameof(EmptyResultMessage));

    internal sealed class DisplayedResult(DataTable table, string sql, IQueryCursor? cursor)
    {
        public DataTable Table { get; } = table;
        public string Sql { get; } = sql;
        public IQueryCursor? Cursor { get; } = cursor;
        public bool CanFetchNext => Cursor?.IsOpen == true;
        public string Filter { get; set; } = "";
        public int? SortColumn { get; set; }
        public ListSortDirection SortDirection { get; set; }
    }
}
