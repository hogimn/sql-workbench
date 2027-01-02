using System.Data;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace SqlWorkbench.Results;

internal sealed partial class QueryResultsPane
{
    private DataRowView? diffDetailsRow;
    private DataRowView? diffDetailsNeighbor;
    private DataRowView? diffTargetRow;
    private readonly List<CellDifference> diffDifferences = [];
    private readonly ListCollectionView diffDetailsView;
    private bool diffExportInProgress;
    private double diffDetailsWidth = 368;

    public bool HasDiffDetailsFocus => diffDetailsGrid.IsKeyboardFocusWithin ||
        vimSearchInput.IsKeyboardFocusWithin && ReferenceEquals(vimSearchGrid, diffDetailsGrid);
    public bool HasVisibleDiffDetails => diffDetailsPane.Visibility == Visibility.Visible;

    private void UpdateDiffDetailsFromCell(object? sender, EventArgs e) =>
        SelectDiffTarget(grid.CurrentCell.Item as DataRowView);

    private void UpdateDiffDetailsFromRow(object sender, SelectionChangedEventArgs e) =>
        SelectDiffTarget(grid.SelectedItem as DataRowView);

    private void SelectDiffTarget(DataRowView? row)
    {
        if (row != null)
        {
            diffTargetRow = row;
            UpdateDiffDetails();
        }
    }

    private void UpdateDiffDetails()
    {
        if (viewModel.DiffRowOrder is not { } order || Table is not { } table)
        {
            SetDiffDetailsVisible(false);
            ClearDiffDetails();
            return;
        }

        SetDiffDetailsVisible(true);
        bool compareAbove = viewModel.CompareAbove;
        diffNeighborColumn.Header = compareAbove ? "Row above" : "Row below";
        var row = diffTargetRow;
        if (row == null || order.NeighborOf(row, compareAbove ? -1 : 1) is not { } neighbor)
        {
            ClearDiffDetails();
            var visibleRows = viewModel.VisibleRows;
            bool isBoundary = row != null && visibleRows.Count > 0 &&
                ReferenceEquals(compareAbove ? visibleRows[0] : visibleRows[^1], row);
            if (!isBoundary)
            {
                diffTargetRow = null;
            }
            diffDetailsStatus.Text = !isBoundary ? "Select a result row to see its changes."
                : compareAbove ? "The first visible row has no row above it."
                : "The last visible row has no next row.";
            return;
        }
        if (ReferenceEquals(diffDetailsRow, row) && ReferenceEquals(diffDetailsNeighbor, neighbor))
        {
            return;
        }

        diffDetailsRow = row;
        diffDetailsNeighbor = neighbor;
        diffDifferences.Clear();
        foreach (DataColumn column in table.Columns)
        {
            object selectedValue = row[column.Ordinal];
            object comparedValue = neighbor[column.Ordinal];
            if (ResultRows.ValuesDiffer(selectedValue, comparedValue))
            {
                diffDifferences.Add(new CellDifference(column.ColumnName, DescribeDiffValue(selectedValue), DescribeDiffValue(comparedValue)));
            }
        }
        ResetDiffVimPosition();
        diffDetailsView.Refresh();
        diffDetailsStatus.Text = diffDifferences.Count switch
        {
            0 => "No differences between the two rows.",
            1 => "1 changed column",
            _ => $"{diffDifferences.Count:N0} changed columns"
        };
    }

    private void SetDiffDetailsVisible(bool visible)
    {
        if (!visible)
        {
            if (diffDetailsPane.Visibility == Visibility.Visible && diffDetailsColumn.ActualWidth > 0)
            {
                diffDetailsWidth = diffDetailsColumn.ActualWidth;
            }
            diffDetailsPane.Visibility = Visibility.Collapsed;
            diffDetailsSplitter.Visibility = Visibility.Collapsed;
            diffDetailsColumn.Width = new GridLength(0);
            diffSplitterColumn.Width = new GridLength(0);
            return;
        }

        if (diffDetailsPane.Visibility != Visibility.Visible)
        {
            diffDetailsColumn.Width = new GridLength(diffDetailsWidth);
            diffSplitterColumn.Width = new GridLength(diffDetailsSplitter.Width);
            diffDetailsPane.Visibility = Visibility.Visible;
            diffDetailsSplitter.Visibility = Visibility.Visible;
        }
    }

    public void AdjustVimWidth(int characterColumns)
    {
        if (characterColumns == 0 || !TryGetDiffSplit(out _, out double minimumWidth, out double maximumWidth))
        {
            return;
        }

        double step = Math.Max(8, grid.FontSize * 0.75);
        double change = HasDiffDetailsFocus ? characterColumns : -characterColumns;
        double currentWidth = diffDetailsColumn.ActualWidth > 0
            ? diffDetailsColumn.ActualWidth : diffDetailsWidth;
        SetDiffDetailsWidth(Math.Clamp(currentWidth + change * step, minimumWidth, maximumWidth));
    }

    public void MaximizeVimWidth()
    {
        if (TryGetDiffSplit(out _, out double minimumWidth, out double maximumWidth))
        {
            SetDiffDetailsWidth(HasDiffDetailsFocus ? maximumWidth : minimumWidth);
        }
    }

    public void EqualizeVimWidths()
    {
        if (TryGetDiffSplit(out Grid layout, out double minimumWidth, out double maximumWidth))
        {
            double targetWidth = (layout.ActualWidth - diffSplitterColumn.ActualWidth) / 2;
            SetDiffDetailsWidth(Math.Clamp(targetWidth, minimumWidth, maximumWidth));
        }
    }

    private bool TryGetDiffSplit(out Grid layout, out double minimumWidth, out double maximumWidth)
    {
        layout = null!;
        minimumWidth = maximumWidth = 0;
        if (diffDetailsPane.Visibility != Visibility.Visible || grid.Parent is not Grid splitLayout)
        {
            return false;
        }

        layout = splitLayout;
        minimumWidth = diffDetailsPane.MinWidth + diffDetailsPane.Margin.Left;
        maximumWidth = Math.Max(minimumWidth,
            layout.ActualWidth - diffSplitterColumn.ActualWidth - resultGridColumn.MinWidth);
        return true;
    }

    private void SetDiffDetailsWidth(double width)
    {
        diffDetailsWidth = width;
        diffDetailsColumn.Width = new GridLength(width);
    }

    private void ClearDiffDetails()
    {
        diffDetailsRow = diffDetailsNeighbor = null;
        if (diffDifferences.Count > 0)
        {
            diffDifferences.Clear();
            ResetDiffVimPosition();
            diffDetailsView.Refresh();
        }
    }

    private void ResetDiffVimPosition()
    {
        diffVim.LastCell = default;
        diffVim.Jumps.Clear();
        diffVim.JumpIndex = -1;
    }

    private bool MatchesDiffFilter(object item)
    {
        string search = diffFilter.Text.Trim();
        return search.Length == 0 || item is CellDifference change &&
            (change.Column.Contains(search, StringComparison.CurrentCultureIgnoreCase) ||
             change.Selected.Contains(search, StringComparison.CurrentCultureIgnoreCase) ||
             change.Compared.Contains(search, StringComparison.CurrentCultureIgnoreCase));
    }

    private static string DescribeDiffValue(object? value) => value switch
    {
        null or DBNull => "NULL",
        "" => "\"\"",
        byte[] bytes => $"0x{Convert.ToHexString(bytes)}",
        _ => ResultRows.DisplayValue(value)
    };

    public void FocusDiffDetails()
    {
        if (diffDetailsPane.Visibility != Visibility.Visible)
        {
            return;
        }

        RememberVimCell();
        FocusVimGrid(diffDetailsGrid);
    }

    private async void ExportDiffDetails(object sender, RoutedEventArgs e) => await ExportDiffDetailsAsync();

    private async Task ExportDiffDetailsAsync()
    {
        if (diffExportInProgress || !diffDetailsGrid.HasItems)
        {
            return;
        }
        var owner = Window.GetWindow(this);
        var dialog = ExcelResultExporter.CreateSaveDialog("row-comparison.xlsx");
        if (dialog.ShowDialog(owner) != true)
        {
            return;
        }

        string[] headers = ["Column", "Selected row", (string)diffNeighborColumn.Header];
        var rows = diffDetailsView.Cast<CellDifference>()
            .Select(change => new object?[] { change.Column, change.Selected, change.Compared }).ToArray();
        diffExportInProgress = true;
        try
        {
            long count = await Task.Run(() => ExcelResultExporter.WriteAsync(dialog.FileName, headers,
                rows.ToAsyncEnumerable(), CancellationToken.None));
            Feedback = $"Exported {count:N0} changed columns to Excel.";
        }
        catch (Exception error)
        {
            Feedback = error.Message;
        }
        finally
        {
            diffExportInProgress = false;
        }
    }

    internal sealed record CellDifference(string Column, string Selected, string Compared);
}
