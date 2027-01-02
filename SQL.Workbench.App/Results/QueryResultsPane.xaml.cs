using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using SqlWorkbench.Editor;

namespace SqlWorkbench.Results;

internal sealed partial class QueryResultsPane : Grid, IQueryResultDisplay
{
    private const int WideResultColumnThreshold = 12;
    private readonly QueryResultsViewModel viewModel;
    private readonly Dictionary<DataGridColumn, int> resultColumns = [];
    private readonly Dictionary<DataGridColumn, Style> diffCellStyles = [];
    private readonly Dictionary<double, Dictionary<DataGridColumn, double>> resultWidthsByFontSize = [];
    private readonly Dictionary<DataGridColumn, double> pinnedResultWidths = [];
    private DataGridColumn? sortColumn;

    public Button Export => exportButton;
    public Button FetchAll => fetchAllButton;
    public Button FetchNext => fetchNextButton;
    public DataTable? Table => viewModel.Table;
    public QueryResultsViewModel.DisplayedResult? ActiveResult => viewModel.ActiveResult;
    public string ScriptResultSummary => viewModel.ScriptResultSummary;
    public IReadOnlyList<DataRowView> VisibleRows => viewModel.VisibleRows;
    public bool IsConnected { get => viewModel.IsConnected; set => viewModel.IsConnected = value; }
    public string Feedback { get => viewModel.Feedback; set => viewModel.Feedback = value; }

    public QueryResultsPane(EditorExecutionState executionState, Func<string, bool>? copyToClipboard = null,
        VimRegisterStore? registerStore = null)
    {
        viewModel = new QueryResultsViewModel(executionState);
        diffDetailsView = new ListCollectionView(diffDifferences);
        InitializeComponent();
        grid.GotKeyboardFocus += (_, _) => lastFocusedDiffDetails = false;
        diffDetailsGrid.GotKeyboardFocus += (_, _) => lastFocusedDiffDetails = true;
        VimRegisterStore sharedRegister = registerStore ?? new VimRegisterStore();
        resultNavigator = CreateVimNavigator(grid, copyToClipboard, sharedRegister);
        diffNavigator = CreateVimNavigator(diffDetailsGrid, copyToClipboard, sharedRegister);
        DataContext = viewModel;
        diffDetailsView.Filter = MatchesDiffFilter;
        diffDetailsGrid.ItemsSource = diffDetailsView;
        diffDirection.SelectionChanged += (_, _) => viewModel.CompareAbove = diffDirection.SelectedIndex == 1;
        diffFilter.TextChanged += (_, _) => diffDetailsView.Refresh();
        viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(QueryResultsViewModel.DiffColumnOrdinals))
            {
                UpdateColumnVisibility();
            }
            if (args.PropertyName == nameof(QueryResultsViewModel.DiffMode))
            {
                UpdateDiffCellStyles();
            }
            if (args.PropertyName is nameof(QueryResultsViewModel.DiffRowOrder) or nameof(QueryResultsViewModel.CompareAbove))
            {
                UpdateDiffDetails();
            }
        };
    }

    private void ClearFilter(object sender, RoutedEventArgs e) => viewModel.SetFilter("");

    public void BindGridZoom(Action<int> adjust)
    {
        EditorZoomCoordinator.BindZoomKeys(grid, adjust);
        EditorZoomCoordinator.BindZoomKeys(diffDetailsGrid, adjust);
    }

    public void SetGridFontSize(double size)
    {
        double previousSize = grid.FontSize;
        if (size > previousSize)
        {
            SaveResultColumnWidths(previousSize);
            ReleasePinnedResultWidths();
        }
        grid.FontSize = size;
        diffDetailsGrid.FontSize = size;
        if (size < previousSize)
        {
            RestoreResultColumnWidths(size);
        }
    }

    private void SaveResultColumnWidths(double fontSize)
    {
        var widths = new Dictionary<DataGridColumn, double>();
        foreach (DataGridColumn column in grid.Columns)
        {
            if (column.Visibility != Visibility.Visible ||
                !(column.Width.IsAuto || column.Width.IsSizeToCells || pinnedResultWidths.ContainsKey(column)))
            {
                continue;
            }

            if (column.ActualWidth > 0)
            {
                widths[column] = column.ActualWidth;
            }
        }
        if (widths.Count > 0)
        {
            resultWidthsByFontSize[fontSize] = widths;
        }
    }

    private void RestoreResultColumnWidths(double fontSize)
    {
        if (!resultWidthsByFontSize.TryGetValue(fontSize, out var widths))
        {
            return;
        }

        foreach (var (column, width) in widths)
        {
            if (grid.Columns.Contains(column) && column.Visibility == Visibility.Visible)
            {
                column.Width = new DataGridLength(width);
                pinnedResultWidths[column] = width;
            }
        }
    }

    private void ReleasePinnedResultWidths()
    {
        foreach (DataGridColumn column in pinnedResultWidths.Keys)
        {
            if (grid.Columns.Contains(column) && column.Width.IsAbsolute &&
                Math.Abs(column.Width.Value - pinnedResultWidths[column]) < 0.01)
            {
                column.Width = DataGridLength.Auto;
            }
        }
        pinnedResultWidths.Clear();
    }

    private void ResetResultColumnWidths()
    {
        ReleasePinnedResultWidths();
        resultWidthsByFontSize.Clear();
    }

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

    public void AppendFetchedRows(QueryResultsViewModel.DisplayedResult target, QueryResult query, bool refresh = true)
    {
        ResetResultColumnWidths();
        viewModel.AppendFetchedRows(target, query, refresh);
    }

    public void RefreshDisplayedRows(QueryResultsViewModel.DisplayedResult target) =>
        viewModel.RefreshDisplayedRows(target);

    private void RenderResult()
    {
        diffTargetRow = null;
        CloseVimSearch();
        resultNavigator.Clear();
        diffNavigator.Clear();
        grid.Columns.Clear();
        diffCellStyles.Clear();
        ResetResultColumnWidths();
        resultColumns.Clear();
        sortColumn = null;

        if (Table != null)
        {
            foreach (DataColumn column in Table.Columns)
            {
                var gridColumn = new DataGridTextColumn
                {
                    Header = column.ColumnName,
                    Binding = new Binding($"[{column.Ordinal}]"),
                    Width = Table.Columns.Count > WideResultColumnThreshold
                        ? DataGridLength.SizeToHeader : DataGridLength.Auto
                };
                resultColumns.Add(gridColumn, column.Ordinal);
                grid.Columns.Add(gridColumn);
            }
        }

        UpdateDiffCellStyles();
        if (ActiveResult?.SortColumn is int ordinal)
        {
            sortColumn = grid.Columns[ordinal];
            sortColumn.SortDirection = ActiveResult.SortDirection;
        }

        UpdateColumnVisibility();
        UpdateDiffDetails();
    }

    private void UpdateColumnVisibility()
    {
        var visible = viewModel.DiffColumnOrdinals;
        foreach (var (column, ordinal) in resultColumns)
        {
            column.Visibility = visible == null || visible.Contains(ordinal)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }
    }

    private void UpdateDiffCellStyles()
    {
        foreach (var (column, ordinal) in resultColumns)
        {
            if (!viewModel.DiffMode)
            {
                column.CellStyle = null;
                continue;
            }

            if (!diffCellStyles.TryGetValue(column, out var style))
            {
                style = CreateCellStyle(ordinal);
                diffCellStyles.Add(column, style);
            }
            column.CellStyle = style;
        }
    }

    private Style CreateCellStyle(int ordinal)
    {
        var comparison = new MultiBinding { Converter = new ChangedCellConverter(ordinal) };
        comparison.Bindings.Add(new Binding());
        comparison.Bindings.Add(new Binding(nameof(QueryResultsViewModel.DiffRowOrder)) { Source = viewModel });
        comparison.Bindings.Add(new Binding(nameof(QueryResultsViewModel.CompareAbove)) { Source = viewModel });

        var trigger = new DataTrigger { Binding = comparison, Value = true };
        trigger.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("WorkbenchSelection")));
        trigger.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Bold));
        var style = new Style(typeof(DataGridCell), grid.CellStyle);
        style.Triggers.Add(trigger);
        return style;
    }

    private sealed class ChangedCellConverter(int ordinal) : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
            values[0] is DataRowView row &&
            values[1] is ResultRows.Order order &&
            values[2] is bool compareAbove &&
            order.NeighborOf(row, compareAbove ? -1 : 1) is { } neighbor &&
            ResultRows.ValuesDiffer(row[ordinal], neighbor[ordinal]);

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }

    private void SortResults(object? sender, DataGridSortingEventArgs e)
    {
        e.Handled = true;
        SortResultColumn(e.Column);
    }

    private void SortResultColumn(DataGridColumn column)
    {
        sortColumn?.SortDirection = null;
        ListSortDirection direction = viewModel.SortBy(resultColumns[column]);
        sortColumn = column;
        sortColumn.SortDirection = direction;
    }
}
