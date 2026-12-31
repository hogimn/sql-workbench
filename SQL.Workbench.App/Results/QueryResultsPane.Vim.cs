using System.Data;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SqlWorkbench.Editor;

namespace SqlWorkbench.Results;

internal sealed partial class QueryResultsPane
{
    private readonly VimGridState resultVim = new();
    private readonly VimGridState diffVim = new();
    private DataGrid? vimSearchGrid;

    private DataGrid VimGrid => HasDiffDetailsFocus ? diffDetailsGrid : grid;
    private VimGridState VimState => ReferenceEquals(VimGrid, grid) ? resultVim : diffVim;

    public bool HasVimFocus => grid.IsKeyboardFocusWithin || vimSearchInput.IsKeyboardFocusWithin || HasDiffDetailsFocus;

    public void FocusVimGrid()
    {
        if (viewModel.HasResult)
        {
            FocusVimGrid(grid);
        }
    }

    private void FocusVimGrid(DataGrid target)
    {
        var state = ReferenceEquals(target, grid) ? resultVim : diffVim;
        var columns = VimColumns(target);
        if (target.Items.Count > 0 && columns.Length > 0)
        {
            var (row, column) = VimCellPosition(target, state.LastCell.IsValid ? state.LastCell : target.CurrentCell, columns);
            SelectVimCell(Math.Max(0, row), columns[Math.Max(0, column)], target: target);
        }
        else
        {
            target.Focus();
        }
    }

    public void RememberVimCell()
    {
        VimState.LastCell = VimState.SearchOrigin.IsValid ? VimState.SearchOrigin : VimGrid.CurrentCell;
        ResetVimMotion();
        CloseVimSearch();
    }

    public bool HandleVimKey(Key key, ModifierKeys modifiers)
    {
        if (vimSearchInput.IsKeyboardFocusWithin)
        {
            if (VimEditorMode.IsEscapeShortcut(key, modifiers))
            {
                VimState.LastCell = VimState.SearchOrigin;
                FocusVimGrid(VimGrid);
                CloseVimSearch();
                return true;
            }
            if (key == Key.Enter && modifiers == ModifierKeys.None)
            {
                string search = vimSearchInput.Text;
                if (search.Length == 0 || FindVimCell(search, VimState.PromptDirection, VimState.SearchOrigin, VimState.PromptCount))
                {
                    if (search.Length > 0)
                    {
                        VimState.SearchTerm = search;
                        VimState.SearchDirection = VimState.PromptDirection;
                    }
                    else
                    {
                        VimState.LastCell = VimState.SearchOrigin;
                        FocusVimGrid(VimGrid);
                    }
                    CloseVimSearch();
                }
                else
                {
                    vimSearchStatus.Text = "No matching cells.";
                }
                return true;
            }
            return false;
        }

        if (VimEditorMode.IsEscapeShortcut(key, modifiers))
        {
            ResetVimMotion();
            return true;
        }
        if (key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl)
        {
            return false;
        }
        if (VimState.PendingCharacter != '\0' && modifiers is (ModifierKeys.None or ModifierKeys.Shift))
        {
            return false; // PreviewTextInput supplies the actual character for f/F/t/T.
        }
        if (modifiers == ModifierKeys.Control)
        {
            int repeat = Math.Max(1, VimState.Count);
            ResetVimMotion();
            return HandleVimControl(key, repeat);
        }
        if (modifiers is not (ModifierKeys.None or ModifierKeys.Shift))
        {
            ResetVimMotion();
            return false;
        }

        char command = VimEditorMode.ReadCommand(key, modifiers == ModifierKeys.Shift);
        if (command is >= '1' and <= '9' || command == '0' && VimState.Count > 0)
        {
            VimState.Count = Math.Min(1_000_000, VimState.Count * 10 + command - '0');
            return true;
        }

        int count = VimState.Count;
        bool pendingG = VimState.PendingG;
        ResetVimMotion();
        if (command == 'g' && !pendingG)
        {
            VimState.Count = count;
            VimState.PendingG = true;
            return true;
        }
        if (pendingG && command != 'g')
        {
            return true;
        }
        if (command is 'n' or 'N')
        {
            if (VimState.SearchTerm.Length > 0)
            {
                FindVimCell(VimState.SearchTerm, command == 'N' ? -VimState.SearchDirection : VimState.SearchDirection,
                    VimGrid.CurrentCell, Math.Max(1, count));
            }
            return true;
        }
        if (command is '/' or '?')
        {
            vimSearchGrid = VimGrid;
            VimState.SearchOrigin = VimGrid.CurrentCell;
            VimState.PromptDirection = command == '/' ? 1 : -1;
            VimState.PromptCount = Math.Max(1, count);
            vimSearchPrompt.Content = command.ToString();
            vimSearchStatus.Text = "";
            vimSearchInput.Text = VimState.SearchTerm;
            vimSearchBar.Visibility = Visibility.Visible;
            vimSearchInput.Focus();
            vimSearchInput.SelectAll();
            return true;
        }
        if (command is 'f' or 'F' or 't' or 'T')
        {
            VimState.PendingCharacter = command;
            VimState.CharacterCount = Math.Max(1, count);
            return true;
        }
        return MoveVimCell(command, key, count);
    }

    private void ResetVimMotion()
    {
        VimState.Count = 0;
        VimState.PendingG = false;
        VimState.PendingCharacter = '\0';
    }

    private bool MoveVimCell(char command, Key key, int count)
    {
        if (command is not ('h' or 'j' or 'k' or 'l' or 'w' or 'b' or 'e' or '0' or '^' or '$' or 'g' or 'G' or '%')
            && key is not (Key.Home or Key.End or Key.PageDown or Key.PageUp))
        {
            return false;
        }
        var columns = VimColumns(VimGrid);
        if (VimGrid.Items.Count == 0 || columns.Length == 0)
        {
            return true;
        }

        var (currentRow, currentColumn) = VimCellPosition(VimGrid, VimGrid.CurrentCell, columns);
        int row = Math.Max(0, currentRow);
        int column = Math.Max(0, currentColumn);
        int repeat = Math.Max(1, count);
        int lastRow = VimGrid.Items.Count - 1;
        int lastColumn = columns.Length - 1;
        bool jump = command is 'g' or 'G' || command == '%' && count is >= 1 and <= 100;
        if (jump)
        {
            row = command switch
            {
                '%' => (int)(((long)VimGrid.Items.Count * count + 99) / 100) - 1,
                'G' when count == 0 => lastRow,
                _ => Math.Min(lastRow, repeat - 1)
            };
            column = FirstNonblankVimColumn(row, columns);
        }
        else if (command is 'w' or 'e' or 'b')
        {
            long position = (long)row * columns.Length + column;
            long target = Math.Clamp(position + (command == 'b' ? -repeat : repeat), 0,
                (long)VimGrid.Items.Count * columns.Length - 1);
            row = (int)(target / columns.Length);
            column = (int)(target % columns.Length);
        }
        else
        {
            switch (command, key)
            {
                case ('h', _): column = Math.Max(0, column - repeat); break;
                case ('l', _): column = (int)Math.Min(lastColumn, (long)column + repeat); break;
                case ('j', _): row = (int)Math.Min(lastRow, (long)row + repeat); break;
                case ('k', _): row = Math.Max(0, row - repeat); break;
                case ('0', _) or (_, Key.Home): column = 0; break;
                case ('^', _): column = FirstNonblankVimColumn(row, columns); break;
                case ('$', _) or (_, Key.End):
                    row = (int)Math.Min(lastRow, (long)row + repeat - 1);
                    column = lastColumn;
                    break;
                case (_, Key.PageDown): row = (int)Math.Min(lastRow, row + (long)VimPageRows() * repeat); break;
                case (_, Key.PageUp): row = (int)Math.Max(0, row - (long)VimPageRows() * repeat); break;
            }
        }
        SelectVimCell(row, columns[column], recordJump: jump);
        return true;
    }

    private int FirstNonblankVimColumn(int row, DataGridColumn[] columns)
    {
        if (VimGrid.Items[row] is { } item)
        {
            for (int index = 0; index < columns.Length; index++)
            {
                if (!string.IsNullOrWhiteSpace(VimCellText(item, columns[index])))
                {
                    return index;
                }
            }
        }
        return 0;
    }

    private int VimPageRows()
    {
        var row = VimGrid.ItemContainerGenerator.ContainerFromItem(VimGrid.CurrentCell.Item) as DataGridRow;
        double rowHeight = row is { ActualHeight: > 0 } ? row.ActualHeight : 24;
        return Math.Max(1, (int)(VimGrid.ActualHeight / rowHeight) - 1);
    }

    private bool HandleVimControl(Key key, int repeat)
    {
        if (key is Key.F or Key.B or Key.D or Key.U)
        {
            var columns = VimColumns(VimGrid);
            var (row, column) = VimCellPosition(VimGrid, VimGrid.CurrentCell, columns);
            if (row >= 0 && column >= 0)
            {
                int page = VimPageRows();
                long distance = (long)(key is Key.D or Key.U ? Math.Max(1, page / 2) : page) * repeat;
                int target = (int)Math.Clamp(row + (key is Key.F or Key.D ? distance : -distance), 0, VimGrid.Items.Count - 1);
                SelectVimCell(target, columns[column]);
            }
            return true;
        }
        if (key is not (Key.O or Key.I))
        {
            return false;
        }
        MoveVimJump(key == Key.O ? -repeat : repeat);
        return true;
    }

    private void HandleVimCharacter(object sender, TextCompositionEventArgs e)
    {
        char command = VimState.PendingCharacter;
        if (command == '\0')
        {
            return;
        }
        ResetVimMotion();
        e.Handled = true;
        if (e.Text.Length == 0)
        {
            return;
        }

        var columns = VimColumns(VimGrid);
        var (row, column) = VimCellPosition(VimGrid, VimGrid.CurrentCell, columns);
        if (row < 0 || column < 0 || VimGrid.Items[row] is not { } item)
        {
            return;
        }
        int direction = command is 'f' or 't' ? 1 : -1;
        int remaining = VimState.CharacterCount;
        for (int index = column + direction; index >= 0 && index < columns.Length; index += direction)
        {
            if (VimCellText(item, columns[index]).Contains(e.Text, StringComparison.CurrentCultureIgnoreCase) && --remaining == 0)
            {
                SelectVimCell(row, columns[command is 't' or 'T' ? index - direction : index]);
                return;
            }
        }
    }

    public void CloseVimSearch()
    {
        vimSearchBar.Visibility = Visibility.Collapsed;
        (ReferenceEquals(vimSearchGrid, diffDetailsGrid) ? diffVim : resultVim).SearchOrigin = default;
        vimSearchGrid = null;
    }

    private static DataGridColumn[] VimColumns(DataGrid target) =>
        [.. target.Columns.Where(column => column.Visibility == Visibility.Visible).OrderBy(column => column.DisplayIndex)];

    private static (int Row, int Column) VimCellPosition(DataGrid target, DataGridCellInfo cell, DataGridColumn[] columns) =>
        cell.IsValid
            ? (target.Items.IndexOf(cell.Item), Array.IndexOf(columns, cell.Column))
            : (-1, -1);

    private bool FindVimCell(string search, int direction, DataGridCellInfo origin, int repeat = 1)
    {
        var columns = VimColumns(VimGrid);
        long cellCount = (long)VimGrid.Items.Count * columns.Length;
        if (cellCount == 0)
        {
            return false;
        }

        var (row, column) = VimCellPosition(VimGrid, origin, columns);
        long position = row >= 0 && column >= 0
            ? (long)row * columns.Length + column
            : direction > 0 ? cellCount - 1 : 0;
        int requestedMatch = repeat;
        for (long checkedCells = 0; checkedCells < cellCount; checkedCells++)
        {
            position = (position + direction + cellCount) % cellCount;
            int nextRow = (int)(position / columns.Length);
            var nextColumn = columns[(int)(position % columns.Length)];
            if (VimGrid.Items[nextRow] is { } item &&
                VimCellText(item, nextColumn).Contains(search, StringComparison.CurrentCultureIgnoreCase) && --repeat == 0)
            {
                SelectVimCell(nextRow, nextColumn, recordJump: true, origin);
                return true;
            }
        }
        int matches = requestedMatch - repeat;
        return matches > 0 && FindVimCell(search, direction, origin, (requestedMatch - 1) % matches + 1);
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

    private void SelectVimCell(int rowIndex, DataGridColumn column, bool recordJump = false,
        DataGridCellInfo origin = default, DataGrid? target = null)
    {
        target ??= VimGrid;
        object item = target.Items[rowIndex];
        var cell = new DataGridCellInfo(item, column);
        if (recordJump)
        {
            RecordVimJump(origin.IsValid ? origin : target.CurrentCell, cell);
        }
        target.Focus();
        target.CurrentCell = cell;
        var state = ReferenceEquals(target, grid) ? resultVim : diffVim;
        state.LastCell = cell;
        target.SelectedCells.Clear();
        target.SelectedCells.Add(cell);
        target.ScrollIntoView(item, column);
    }
    private void RecordVimJump(DataGridCellInfo origin, DataGridCellInfo target)
    {
        if (!origin.IsValid || origin == target)
        {
            return;
        }
        VimState.Jumps.RemoveRange(VimState.JumpIndex + 1, VimState.Jumps.Count - VimState.JumpIndex - 1);
        if (VimState.Jumps.Count == 0 || VimState.Jumps[^1] != origin)
        {
            VimState.Jumps.Add(origin);
        }
        VimState.Jumps.Add(target);
        if (VimState.Jumps.Count > 100)
        {
            VimState.Jumps.RemoveRange(0, VimState.Jumps.Count - 100);
        }
        VimState.JumpIndex = VimState.Jumps.Count - 1;
    }

    private void MoveVimJump(int distance)
    {
        var columns = VimColumns(VimGrid);
        int direction = Math.Sign(distance);
        int remaining = Math.Abs(distance);
        for (int index = VimState.JumpIndex + direction; index >= 0 && index < VimState.Jumps.Count; index += direction)
        {
            var (row, column) = VimCellPosition(VimGrid, VimState.Jumps[index], columns);
            if (row >= 0 && column >= 0 && --remaining == 0)
            {
                VimState.JumpIndex = index;
                SelectVimCell(row, columns[column]);
                return;
            }
        }
    }

    private sealed class VimGridState
    {
        public string SearchTerm = "";
        public DataGridCellInfo SearchOrigin;
        public int SearchDirection = 1;
        public int PromptDirection = 1;
        public int PromptCount = 1;
        public DataGridCellInfo LastCell;
        public int Count;
        public bool PendingG;
        public char PendingCharacter;
        public int CharacterCount;
        public readonly List<DataGridCellInfo> Jumps = [];
        public int JumpIndex = -1;

        public void ClearResult()
        {
            SearchTerm = "";
            LastCell = default;
            Count = 0;
            PendingG = false;
            PendingCharacter = '\0';
            Jumps.Clear();
            JumpIndex = -1;
        }
    }
}
