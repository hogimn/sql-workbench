using System.ComponentModel;
using System.Data;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace SqlWorkbench.Results;

internal sealed partial class QueryResultsPane : Grid, IQueryResultDisplay
{
    private readonly QueryResultsViewModel viewModel;
    private readonly Dictionary<DataGridColumn, int> resultColumns = [];
    private DataGridColumn? sortColumn;

    public Button Export => exportButton;
    public Button ExportFull => exportFullButton;
    public Button FetchAll => fetchAllButton;
    public Button FetchNext => fetchNextButton;
    public DataTable? Table => viewModel.Table;
    public QueryResultsViewModel.DisplayedResult? ActiveResult => viewModel.ActiveResult;
    public string ScriptResultSummary => viewModel.ScriptResultSummary;
    public IReadOnlyList<DataRowView> VisibleRows => viewModel.VisibleRows;
    public bool IsConnected { get => viewModel.IsConnected; set => viewModel.IsConnected = value; }
    public string Feedback { get => viewModel.Feedback; set => viewModel.Feedback = value; }

    public QueryResultsPane(EditorExecutionState executionState)
    {
        viewModel = new QueryResultsViewModel(executionState);
        InitializeComponent();
        DataContext = viewModel;
    }

    private void ClearFilter(object sender, RoutedEventArgs e) => viewModel.SetFilter("");

    public void Clear()
    {
        viewModel.Clear();
        scriptResults.Items.Clear();
        scriptResults.Visibility = Visibility.Collapsed;
        RenderResult();
    }

    public void ShowQueryResult(QueryResult query, string sql)
    {
        scriptResults.Items.Clear();
        scriptResults.Visibility = Visibility.Collapsed;
        viewModel.ShowQueryResult(query, sql);
        RenderResult();
    }

    public void AddScriptResult(int statement, QueryResult query, string sql)
    {
        var result = viewModel.AddScriptResult(query, sql);
        var tab = new TabItem { Header = $"Statement {statement}", Tag = result };
        scriptResults.Items.Add(tab);
        scriptResults.Visibility = Visibility.Visible;
        scriptResults.SelectedItem = tab;
        if (scriptResults.Items.Count > viewModel.ScriptResults.Count)
        {
            scriptResults.Items.RemoveAt(0);
        }
    }

    private void SelectScriptResult(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.Source, scriptResults))
        {
            return;
        }
        viewModel.SelectResult((scriptResults.SelectedItem as TabItem)?.Tag as QueryResultsViewModel.DisplayedResult);
        RenderResult();
    }

    public void AppendFetchedRows(QueryResultsViewModel.DisplayedResult target, QueryResult query, bool refresh = true) =>
        viewModel.AppendFetchedRows(target, query, refresh);

    public void RefreshDisplayedRows(QueryResultsViewModel.DisplayedResult target) =>
        viewModel.RefreshDisplayedRows(target);

    private void RenderResult()
    {
        grid.Columns.Clear();
        resultColumns.Clear();
        sortColumn = null;

        if (Table != null)
        {
            foreach (DataColumn column in Table.Columns)
            {
                var gridColumn = new DataGridTextColumn
                {
                    Header = column.ColumnName,
                    Binding = new Binding($"[{column.Ordinal}]")
                };
                resultColumns.Add(gridColumn, column.Ordinal);
                grid.Columns.Add(gridColumn);
            }
        }

        if (ActiveResult?.SortColumn is int ordinal)
        {
            sortColumn = grid.Columns[ordinal];
            sortColumn.SortDirection = ActiveResult.SortDirection;
        }
    }

    private void SortResults(object? sender, DataGridSortingEventArgs e)
    {
        e.Handled = true;
        sortColumn?.SortDirection = null;
        ListSortDirection direction = viewModel.SortBy(resultColumns[e.Column]);
        sortColumn = e.Column;
        sortColumn.SortDirection = direction;
    }
}
