using System.Data;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SqlWorkbench.Editor;

namespace SqlWorkbench.Results;

internal sealed partial class QueryResultsPane
{
    private string vimSearchTerm = "";
    private DataGridCellInfo vimSearchOrigin;
    private int vimSearchDirection = 1;
    private int vimPromptDirection = 1;
    private int vimPromptCount = 1;
    private DataGridCellInfo lastVimCell;
    private int vimCount;
    private bool vimPendingG;
    private char vimPendingCharacter;
    private int vimCharacterCount;
    private readonly List<DataGridCellInfo> vimJumps = [];
    private int vimJumpIndex = -1;

    public bool HasVimFocus => grid.IsKeyboardFocusWithin || vimSearchInput.IsKeyboardFocusWithin;

    public void FocusVimGrid()
    {
        if (!viewModel.HasResult)
        {
            return;
        }

        var columns = VimColumns();
        if (grid.Items.Count > 0 && columns.Length > 0)
        {
            var (row, column) = VimCellPosition(lastVimCell.IsValid ? lastVimCell : grid.CurrentCell, columns);
            SelectVimCell(Math.Max(0, row), columns[Math.Max(0, column)]);
        }
        else
        {
            grid.Focus();
        }
    }

    public void RememberVimCell()
    {
        lastVimCell = vimSearchOrigin.IsValid ? vimSearchOrigin : grid.CurrentCell;
        ResetVimMotion();
        CloseVimSearch();
    }

    public bool HandleVimKey(Key key, ModifierKeys modifiers)
    {
        if (vimSearchInput.IsKeyboardFocusWithin)
        {
            if (VimEditorMode.IsEscapeShortcut(key, modifiers))
            {
                lastVimCell = vimSearchOrigin;
                FocusVimGrid();
                CloseVimSearch();
                return true;
            }
            if (key == Key.Enter && modifiers == ModifierKeys.None)
            {
                string search = vimSearchInput.Text;
                if (search.Length == 0 || FindVimCell(search, vimPromptDirection, vimSearchOrigin, vimPromptCount))
                {
                    if (search.Length > 0)
                    {
                        vimSearchTerm = search;
                        vimSearchDirection = vimPromptDirection;
                    }
                    else
                    {
                        lastVimCell = vimSearchOrigin;
                        FocusVimGrid();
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
        if (vimPendingCharacter != '\0' && modifiers is (ModifierKeys.None or ModifierKeys.Shift))
        {
            return false; // PreviewTextInput supplies the actual character for f/F/t/T.
        }
        if (modifiers == ModifierKeys.Control)
        {
            int repeat = Math.Max(1, vimCount);
            ResetVimMotion();
            return HandleVimControl(key, repeat);
        }
        if (modifiers is not (ModifierKeys.None or ModifierKeys.Shift))
        {
            ResetVimMotion();
            return false;
        }

        char command = VimEditorMode.ReadCommand(key, modifiers == ModifierKeys.Shift);
        if (command is >= '1' and <= '9' || command == '0' && vimCount > 0)
        {
            vimCount = Math.Min(1_000_000, vimCount * 10 + command - '0');
            return true;
        }

        int count = vimCount;
        bool pendingG = vimPendingG;
        ResetVimMotion();
        if (command == 'g' && !pendingG)
        {
            vimCount = count;
            vimPendingG = true;
            return true;
        }
        if (pendingG && command != 'g')
        {
            return true;
        }
        if (command is 'n' or 'N')
        {
            if (vimSearchTerm.Length > 0)
            {
                FindVimCell(vimSearchTerm, command == 'N' ? -vimSearchDirection : vimSearchDirection,
                    grid.CurrentCell, Math.Max(1, count));
            }
            return true;
        }
        if (command is '/' or '?')
        {
            vimSearchOrigin = grid.CurrentCell;
            vimPromptDirection = command == '/' ? 1 : -1;
            vimPromptCount = Math.Max(1, count);
            vimSearchPrompt.Content = command.ToString();
            vimSearchStatus.Text = "";
            vimSearchInput.Text = vimSearchTerm;
            vimSearchBar.Visibility = Visibility.Visible;
            vimSearchInput.Focus();
            vimSearchInput.SelectAll();
            return true;
        }
        if (command is 'f' or 'F' or 't' or 'T')
        {
            vimPendingCharacter = command;
            vimCharacterCount = Math.Max(1, count);
            return true;
        }
        return MoveVimCell(command, key, count);
    }

    private void ResetVimMotion()
    {
        vimCount = 0;
        vimPendingG = false;
        vimPendingCharacter = '\0';
    }

    private bool MoveVimCell(char command, Key key, int count)
    {
        if (command is not ('h' or 'j' or 'k' or 'l' or 'w' or 'b' or 'e' or '0' or '^' or '$' or 'g' or 'G' or '%')
            && key is not (Key.Home or Key.End or Key.PageDown or Key.PageUp))
        {
            return false;
        }
        var columns = VimColumns();
        if (grid.Items.Count == 0 || columns.Length == 0)
        {
            return true;
        }

        var (currentRow, currentColumn) = VimCellPosition(grid.CurrentCell, columns);
        int row = Math.Max(0, currentRow);
        int column = Math.Max(0, currentColumn);
        int repeat = Math.Max(1, count);
        int lastRow = grid.Items.Count - 1;
        int lastColumn = columns.Length - 1;
        bool jump = command is 'g' or 'G' || command == '%' && count is >= 1 and <= 100;
        if (jump)
        {
            row = command switch
            {
                '%' => (int)(((long)grid.Items.Count * count + 99) / 100) - 1,
                'G' when count == 0 => lastRow,
                _ => Math.Min(lastRow, repeat - 1)
            };
            column = FirstNonblankVimColumn(row, columns);
        }
        else if (command is 'w' or 'e' or 'b')
        {
            long position = (long)row * columns.Length + column;
            long target = Math.Clamp(position + (command == 'b' ? -repeat : repeat), 0,
                (long)grid.Items.Count * columns.Length - 1);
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
        if (grid.Items[row] is DataRowView item)
        {
            for (int index = 0; index < columns.Length; index++)
            {
                if (!string.IsNullOrWhiteSpace(ResultRows.DisplayValue(item[resultColumns[columns[index]]])))
                {
                    return index;
                }
            }
        }
        return 0;
    }

    private int VimPageRows()
    {
        var row = grid.ItemContainerGenerator.ContainerFromItem(grid.CurrentCell.Item) as DataGridRow;
        double rowHeight = row is { ActualHeight: > 0 } ? row.ActualHeight : 24;
        return Math.Max(1, (int)(grid.ActualHeight / rowHeight) - 1);
    }

    private bool HandleVimControl(Key key, int repeat)
    {
        if (key is Key.F or Key.B or Key.D or Key.U)
        {
            var columns = VimColumns();
            var (row, column) = VimCellPosition(grid.CurrentCell, columns);
            if (row >= 0 && column >= 0)
            {
                int page = VimPageRows();
                long distance = (long)(key is Key.D or Key.U ? Math.Max(1, page / 2) : page) * repeat;
                int target = (int)Math.Clamp(row + (key is Key.F or Key.D ? distance : -distance), 0, grid.Items.Count - 1);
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
        char command = vimPendingCharacter;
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

        var columns = VimColumns();
        var (row, column) = VimCellPosition(grid.CurrentCell, columns);
        if (row < 0 || column < 0 || grid.Items[row] is not DataRowView item)
        {
            return;
        }
        int direction = command is 'f' or 't' ? 1 : -1;
        int remaining = vimCharacterCount;
        for (int index = column + direction; index >= 0 && index < columns.Length; index += direction)
        {
            if (ResultRows.CellContainsText(item, resultColumns[columns[index]], e.Text) && --remaining == 0)
            {
                SelectVimCell(row, columns[command is 't' or 'T' ? index - direction : index]);
                return;
            }
        }
    }

    public void CloseVimSearch()
    {
        vimSearchBar.Visibility = Visibility.Collapsed;
        vimSearchOrigin = default;
    }

    private DataGridColumn[] VimColumns() =>
        [.. grid.Columns.Where(column => column.Visibility == Visibility.Visible).OrderBy(column => column.DisplayIndex)];

    private (int Row, int Column) VimCellPosition(DataGridCellInfo cell, DataGridColumn[] columns) =>
        cell.IsValid
            ? (grid.Items.IndexOf(cell.Item), Array.IndexOf(columns, cell.Column))
            : (-1, -1);

    private bool FindVimCell(string search, int direction, DataGridCellInfo origin, int repeat = 1)
    {
        var columns = VimColumns();
        long cellCount = (long)grid.Items.Count * columns.Length;
        if (cellCount == 0)
        {
            return false;
        }

        var (row, column) = VimCellPosition(origin, columns);
        long position = row >= 0 && column >= 0
            ? (long)row * columns.Length + column
            : direction > 0 ? cellCount - 1 : 0;
        int requestedMatch = repeat;
        for (long checkedCells = 0; checkedCells < cellCount; checkedCells++)
        {
            position = (position + direction + cellCount) % cellCount;
            int nextRow = (int)(position / columns.Length);
            var nextColumn = columns[(int)(position % columns.Length)];
            if (grid.Items[nextRow] is DataRowView item &&
                ResultRows.CellContainsText(item, resultColumns[nextColumn], search) && --repeat == 0)
            {
                SelectVimCell(nextRow, nextColumn, recordJump: true, origin);
                return true;
            }
        }
        int matches = requestedMatch - repeat;
        return matches > 0 && FindVimCell(search, direction, origin, (requestedMatch - 1) % matches + 1);
    }

    private void SelectVimCell(int rowIndex, DataGridColumn column, bool recordJump = false, DataGridCellInfo origin = default)
    {
        object item = grid.Items[rowIndex];
        var cell = new DataGridCellInfo(item, column);
        if (recordJump)
        {
            RecordVimJump(origin.IsValid ? origin : grid.CurrentCell, cell);
        }
        grid.Focus();
        grid.CurrentCell = cell;
        lastVimCell = cell;
        grid.SelectedCells.Clear();
        grid.SelectedCells.Add(cell);
        grid.ScrollIntoView(item, column);
    }

    private void RecordVimJump(DataGridCellInfo origin, DataGridCellInfo target)
    {
        if (!origin.IsValid || origin == target)
        {
            return;
        }
        vimJumps.RemoveRange(vimJumpIndex + 1, vimJumps.Count - vimJumpIndex - 1);
        if (vimJumps.Count == 0 || vimJumps[^1] != origin)
        {
            vimJumps.Add(origin);
        }
        vimJumps.Add(target);
        if (vimJumps.Count > 100)
        {
            vimJumps.RemoveRange(0, vimJumps.Count - 100);
        }
        vimJumpIndex = vimJumps.Count - 1;
    }

    private void MoveVimJump(int distance)
    {
        var columns = VimColumns();
        int direction = Math.Sign(distance);
        int remaining = Math.Abs(distance);
        for (int index = vimJumpIndex + direction; index >= 0 && index < vimJumps.Count; index += direction)
        {
            var (row, column) = VimCellPosition(vimJumps[index], columns);
            if (row >= 0 && column >= 0 && --remaining == 0)
            {
                vimJumpIndex = index;
                SelectVimCell(row, columns[column]);
                return;
            }
        }
    }
}
