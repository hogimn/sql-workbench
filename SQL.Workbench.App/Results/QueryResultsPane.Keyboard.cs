using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Input;
using SqlWorkbench.Help;

namespace SqlWorkbench.Results;

internal sealed partial class QueryResultsPane
{
    public void RefreshShortcutLabels(WorkbenchShortcuts shortcuts)
    {
        diffModeToggle.ToolTip = $"Highlight changes ({shortcuts.Display(ShortcutAction.ToggleDiff)}).";
        changedColumnsToggle.ToolTip = $"Keep the first column and hide unchanged columns ({shortcuts.Display(ShortcutAction.ToggleChangedColumns)}).";
        diffDirection.ToolTip = $"Switch comparison direction ({shortcuts.Display(ShortcutAction.ReverseDiff)}).";
        FetchAll.ToolTip = $"Load all remaining rows into the grid ({shortcuts.Display(ShortcutAction.FetchAll)}). Large results may use substantial memory.";
        Export.ToolTip = $"Save visible rows in the current sort order ({shortcuts.Display(ShortcutAction.Export)}).";
    }

    internal bool HandleResultsShortcut(Key key, ModifierKeys modifiers, WorkbenchShortcuts? shortcuts = null)
    {
        bool fromComparison = diffDetailsPane.IsKeyboardFocusWithin || HasDiffDetailsFocus;
        if (modifiers == ModifierKeys.None && key is (Key.Escape or Key.Enter) &&
            (resultFilter.IsKeyboardFocusWithin || diffFilter.IsKeyboardFocusWithin))
        {
            FocusVimGrid(fromComparison ? diffDetailsGrid : grid);
            return true;
        }
        if (!viewModel.HasResult)
        {
            return false;
        }

        switch ((shortcuts ?? WorkbenchShortcuts.Default).ResolveResult(key, modifiers))
        {
            case ShortcutAction.ToggleDiff:
                if (fromComparison && viewModel.DiffMode)
                {
                    RememberVimCell();
                    FocusVimGrid(grid);
                }
                viewModel.DiffMode = !viewModel.DiffMode;
                return true;
            case ShortcutAction.ToggleChangedColumns when viewModel.DiffMode:
                RememberVimCell();
                viewModel.ChangedColumnsOnly = !viewModel.ChangedColumnsOnly;
                FocusVimGrid(fromComparison ? diffDetailsGrid : grid);
                return true;
            case ShortcutAction.ReverseDiff when viewModel.DiffMode:
                diffDirection.SelectedIndex = viewModel.CompareAbove ? 0 : 1;
                if (fromComparison)
                {
                    FocusVimGrid(diffDetailsGrid);
                }
                return true;
            case ShortcutAction.Filter:
                var filter = fromComparison ? diffFilter : resultFilter;
                if (filter.IsEnabled)
                {
                    RememberVimCell();
                    filter.Focus();
                    filter.SelectAll();
                }
                return true;
            case ShortcutAction.Sort:
                SortCurrentGridColumn(fromComparison ? diffDetailsGrid : grid);
                return true;
            case ShortcutAction.Export:
                if (fromComparison)
                {
                    _ = ExportDiffDetailsAsync();
                }
                else if (Export.IsEnabled && Export.Command is { } export && export.CanExecute(null))
                {
                    export.Execute(null);
                }
                return true;
            case ShortcutAction.FetchAll when !fromComparison:
                if (FetchAll.IsEnabled && FetchAll.Command is { } fetchAll && fetchAll.CanExecute(null))
                {
                    fetchAll.Execute(null);
                }
                return true;
            default:
                return false;
        }
    }

    private void SortCurrentGridColumn(DataGrid target)
    {
        var column = target.CurrentCell.Column ?? VimDataGridNavigator.VisibleColumns(target).FirstOrDefault();
        if (column == null)
        {
            return;
        }
        RememberVimCell();
        if (ReferenceEquals(target, grid))
        {
            SortResultColumn(column);
            FocusVimGrid(target);
            return;
        }

        var direction = column.SortDirection == ListSortDirection.Ascending
            ? ListSortDirection.Descending : ListSortDirection.Ascending;
        using (diffDetailsView.DeferRefresh())
        {
            diffDetailsView.SortDescriptions.Clear();
            diffDetailsView.SortDescriptions.Add(new SortDescription(column.SortMemberPath, direction));
            foreach (var other in target.Columns)
            {
                other.SortDirection = ReferenceEquals(other, column) ? direction : null;
            }
        }
        FocusVimGrid(target);
    }
}
