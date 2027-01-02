using System.Data;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SqlWorkbench.Editor;
using SqlWorkbench.Mvvm;

namespace SqlWorkbench.Results;

internal sealed partial class QueryResultsPane
{
    private readonly VimDataGridNavigator resultNavigator;
    private readonly VimDataGridNavigator diffNavigator;
    private DataGrid? vimSearchGrid;
    private bool lastFocusedDiffDetails;

    private DataGrid VimGrid => HasDiffDetailsFocus ? diffDetailsGrid : grid;
    private VimDataGridNavigator CurrentNavigator => NavigatorFor(VimGrid);
    internal string VimRegisterText => CurrentNavigator.RegisterText;

    private VimDataGridNavigator CreateVimNavigator(DataGrid target, Func<string, bool>? copyToClipboard,
        VimRegisterStore registerStore) =>
        new(target, VimCellText, vimSearchBar, vimSearchPrompt, vimSearchInput, vimSearchStatus,
            copyToClipboard ?? TryCopyToClipboard, registerStore, searchOwner => vimSearchGrid = searchOwner);

    private VimDataGridNavigator NavigatorFor(DataGrid target) =>
        ReferenceEquals(target, grid) ? resultNavigator : diffNavigator;

    public bool HasVimFocus => grid.IsKeyboardFocusWithin || vimSearchInput.IsKeyboardFocusWithin || HasDiffDetailsFocus;

    public int TakeVimCount() => CurrentNavigator.TakeVimCount();

    public void FocusVimGrid()
    {
        if (viewModel.HasResult)
        {
            FocusVimGrid(grid);
        }
    }

    public void FocusResultGrid() => FocusVimGrid(grid);

    public void FocusLastVimGrid()
    {
        if (viewModel.HasResult)
        {
            FocusVimGrid(lastFocusedDiffDetails && diffDetailsPane.Visibility == Visibility.Visible
                ? diffDetailsGrid : grid);
        }
    }

    private void FocusVimGrid(DataGrid target)
    {
        lastFocusedDiffDetails = ReferenceEquals(target, diffDetailsGrid);
        NavigatorFor(target).Focus();
    }

    public void RememberVimCell() => CurrentNavigator.RememberCell();

    public bool HandleVimKey(Key key, ModifierKeys modifiers) => CurrentNavigator.HandleKey(key, modifiers);

    public void CloseVimSearch()
    {
        if (vimSearchGrid is { } target)
        {
            NavigatorFor(target).CloseSearch();
        }
        else
        {
            vimSearchBar.Visibility = Visibility.Collapsed;
        }
    }

    private void HandleVimCharacter(object sender, TextCompositionEventArgs e)
    {
        if (sender is DataGrid target)
        {
            NavigatorFor(target).HandleCharacterInput(e);
        }
    }

    private string VimCellText(object item, DataGridColumn column) => item switch
    {
        DataRowView row => ResultRows.DisplayValue(row[resultColumns[column]]),
        CellDifference difference => column.SortMemberPath switch
        {
            nameof(CellDifference.Selected) => difference.Selected,
            nameof(CellDifference.Compared) => difference.Compared,
            _ => difference.Column
        },
        _ => ""
    };

    private bool TryCopyToClipboard(string text)
    {
        if (WpfWorkbenchInteraction.TryCopyText(text))
        {
            return true;
        }
        Feedback = "Could not access the clipboard. Try again.";
        return false;
    }
}
