using System.Data;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ICSharpCode.AvalonEdit.Document;
using SqlWorkbench.Editor;
using SqlWorkbench.Mvvm;

namespace SqlWorkbench.Results;

internal sealed partial class QueryResultsPane
{
    private readonly VimGridState resultVim = new();
    private readonly VimGridState diffVim = new();
    private readonly VimReadOnlyCopyController resultCopy;
    private readonly VimReadOnlyCopyController diffCopy;
    private DataGrid? vimSearchGrid;
    private bool lastFocusedDiffDetails;

    private DataGrid VimGrid => HasDiffDetailsFocus ? diffDetailsGrid : grid;
    private VimGridState VimState => ReferenceEquals(VimGrid, grid) ? resultVim : diffVim;
    private VimReadOnlyCopyController CopyState(DataGrid target) => ReferenceEquals(target, grid) ? resultCopy : diffCopy;
    internal string VimRegisterText => CopyState(VimGrid).RegisterText;

    private VimReadOnlyCopyController CreateCopyState(DataGrid target, Func<string, bool>? copyToClipboard,
        VimRegisterStore registerStore) =>
        new(() => CurrentVimPosition(target), request => YankVimMotion(target, request),
            selection => YankVimVisual(target, selection), selection => ShowVimVisualSelection(target, selection),
            copyToClipboard ?? TryCopyToClipboard, registerStore);

    public bool HasVimFocus => grid.IsKeyboardFocusWithin || vimSearchInput.IsKeyboardFocusWithin || HasDiffDetailsFocus;

    public int TakeVimCount()
    {
        int repeat = VimState.Count;
        ResetVimMotion();
        return Math.Max(1, repeat);
    }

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
        CopyState(VimGrid).CancelSelection();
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

        if (CopyState(VimGrid).HandleKey(key, modifiers))
        {
            ResetVimMotion();
            return true;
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
        if (CopyState(VimGrid).HandleCharacterInput(e))
        {
            return;
        }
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
        CopyState(target).PositionChanged();
    }

    private (int Row, int Column) CurrentVimPosition(DataGrid target) =>
        VimCellPosition(target, target.CurrentCell, VimColumns(target));

    private VimRegister? YankVimMotion(DataGrid target, VimYankRequest request)
    {
        var columns = VimColumns(target);
        var (row, column) = CurrentVimPosition(target);
        if (row < 0 || column < 0)
        {
            return null;
        }

        if (request.Kind == VimYankKind.TextObject)
        {
            return CharacterRegister(YankTextObject(VimCellText(target.Items[row], columns[column]),
                request.TextObject, request.Around, request.Count));
        }
        if (request.Kind == VimYankKind.Line)
        {
            return LineRegister(CopyVimRows(target, row, Math.Min(target.Items.Count - 1, row + request.Count - 1)));
        }
        if (request.Command is 'f' or 'F' or 't' or 'T')
        {
            return CharacterRegister(YankCharacter(VimCellText(target.Items[row], columns[column]),
                request.Command, request.Character, request.Count));
        }

        int lastRow = target.Items.Count - 1;
        int lastColumn = columns.Length - 1;
        if (request.Modifiers == ModifierKeys.Control && request.Key is Key.F or Key.B or Key.D or Key.U)
        {
            int page = VimPageRows();
            int distance = request.Key is Key.D or Key.U ? Math.Max(1, page / 2) : page;
            int destination = (int)Math.Clamp(row + (long)(request.Key is Key.F or Key.D ? distance : -distance) * request.Count,
                0, lastRow);
            return LineRegister(CopyVimRows(target, Math.Min(row, destination), Math.Max(row, destination)));
        }
        if (request.Key == Key.Home)
        {
            return CharacterRegister(CopyVimCells(target, row, 0, row, column, columns));
        }
        if (request.Key == Key.End)
        {
            return CharacterRegister(CopyVimCells(target, row, column, row, lastColumn, columns));
        }
        if (request.Key == Key.PageDown)
        {
            return LineRegister(CopyVimRows(target, row,
                (int)Math.Min(lastRow, (long)row + (long)VimPageRows() * request.Count)));
        }
        if (request.Key == Key.PageUp)
        {
            return LineRegister(CopyVimRows(target, (int)Math.Max(0, row - (long)VimPageRows() * request.Count), row));
        }

        return request.Command switch
        {
            'j' => LineRegister(CopyVimRows(target, row, (int)Math.Min(lastRow, (long)row + request.Count))),
            'k' => LineRegister(CopyVimRows(target, Math.Max(0, row - request.Count), row)),
            'G' => LineRegister(CopyVimRows(target, row, lastRow)),
            'h' => CharacterRegister(CopyVimCells(target, row, Math.Max(0, column - request.Count), row, column, columns)),
            'l' => CharacterRegister(CopyVimCells(target, row, column, row,
                (int)Math.Min(lastColumn, (long)column + request.Count), columns)),
            '0' or '^' => CharacterRegister(CopyVimCells(target, row, 0, row, column, columns)),
            '$' => CharacterRegister(CopyVimCells(target, row, column, row, lastColumn, columns)),
            'w' or 'e' => CharacterRegister(YankTextObject(VimCellText(target.Items[row], columns[column]), 'w', false, request.Count)),
            'b' => CharacterRegister(YankTextObject(VimCellText(target.Items[row], columns[column]), 'w', false, 1)),
            '%' => CharacterRegister(YankMatchingBracket(VimCellText(target.Items[row], columns[column]))),
            _ => null
        };
    }

    private VimRegister? YankVimVisual(DataGrid target, VimReadOnlyVisualSelection selection)
    {
        var columns = VimColumns(target);
        if (columns.Length == 0 || target.Items.Count == 0)
        {
            return null;
        }

        IEnumerable<(int Row, int Column)> cells = selection.Mode switch
        {
            VimReadOnlySelectionMode.Line => Enumerable.Range(
                Math.Max(0, Math.Min(selection.AnchorRow, selection.Row)),
                Math.Min(target.Items.Count - 1, Math.Max(selection.AnchorRow, selection.Row)) -
                Math.Max(0, Math.Min(selection.AnchorRow, selection.Row)) + 1)
                .SelectMany(row => Enumerable.Range(0, columns.Length).Select(column => (row, column))),
            VimReadOnlySelectionMode.Block => Enumerable.Range(
                Math.Max(0, Math.Min(selection.AnchorRow, selection.Row)),
                Math.Min(target.Items.Count - 1, Math.Max(selection.AnchorRow, selection.Row)) -
                Math.Max(0, Math.Min(selection.AnchorRow, selection.Row)) + 1)
                .SelectMany(row => Enumerable.Range(
                    Math.Max(0, Math.Min(selection.AnchorColumn, selection.Column)),
                    Math.Min(columns.Length - 1, Math.Max(selection.AnchorColumn, selection.Column)) -
                    Math.Max(0, Math.Min(selection.AnchorColumn, selection.Column)) + 1)
                    .Select(column => (row, column))),
            _ => VimCellRange(selection.AnchorRow, selection.AnchorColumn, selection.Row, selection.Column, columns.Length)
        };
        string text = CopyVimCells(target, cells, columns);
        return selection.Mode switch
        {
            VimReadOnlySelectionMode.Line => new VimRegister(text, Linewise: true),
            VimReadOnlySelectionMode.Block => new VimRegister(text, Linewise: false, Blockwise: true),
            _ => new VimRegister(text, Linewise: false)
        };
    }

    private static VimRegister? CharacterRegister(string? text) => text == null ? null : new VimRegister(text, Linewise: false);
    private static VimRegister LineRegister(string text) => new(text, Linewise: true);

    private void ShowVimVisualSelection(DataGrid target, VimReadOnlyVisualSelection? selection)
    {
        var columns = VimColumns(target);
        target.SelectedCells.Clear();
        IEnumerable<(int Row, int Column)> cells;
        if (selection == null)
        {
            var (row, column) = CurrentVimPosition(target);
            cells = row >= 0 && column >= 0 ? [(row, column)] : [];
        }
        else
        {
            var value = selection.Value;
            cells = value.Mode switch
            {
                VimReadOnlySelectionMode.Line => GridRange(target, columns, value.AnchorRow, 0,
                    value.Row, columns.Length - 1, linewise: true),
                VimReadOnlySelectionMode.Block => GridRange(target, columns, value.AnchorRow, value.AnchorColumn,
                    value.Row, value.Column, linewise: false),
                _ => VimCellRange(value.AnchorRow, value.AnchorColumn, value.Row, value.Column, columns.Length)
            };
        }
        foreach (var (row, column) in cells)
        {
            if (row >= 0 && row < target.Items.Count && column >= 0 && column < columns.Length)
            {
                target.SelectedCells.Add(new DataGridCellInfo(target.Items[row], columns[column]));
            }
        }
    }

    private string CopyVimRows(DataGrid target, int first, int last)
    {
        var columns = VimColumns(target);
        return string.Join(Environment.NewLine, Enumerable.Range(first, last - first + 1)
            .Select(row => string.Join("\t", columns.Select(column => VimCellText(target.Items[row], column)))));
    }

    private string CopyVimCells(DataGrid target, int firstRow, int firstColumn, int lastRow, int lastColumn,
        DataGridColumn[] columns) =>
        CopyVimCells(target, VimCellRange(firstRow, firstColumn, lastRow, lastColumn, columns.Length), columns);

    private string CopyVimCells(DataGrid target, IEnumerable<(int Row, int Column)> cells, DataGridColumn[] columns) =>
        string.Join(Environment.NewLine, cells.GroupBy(cell => cell.Row).OrderBy(row => row.Key)
            .Select(row => string.Join("\t", row.OrderBy(cell => cell.Column)
                .Select(cell => VimCellText(target.Items[cell.Row], columns[cell.Column])))));

    private static IEnumerable<(int Row, int Column)> VimCellRange(int firstRow, int firstColumn, int lastRow,
        int lastColumn, int columnCount)
    {
        int start = firstRow * columnCount + firstColumn;
        int end = lastRow * columnCount + lastColumn;
        for (int position = Math.Min(start, end); position <= Math.Max(start, end); position++)
        {
            yield return (position / columnCount, position % columnCount);
        }
    }

    private static IEnumerable<(int Row, int Column)> GridRange(DataGrid target, DataGridColumn[] columns,
        int anchorRow, int anchorColumn, int row, int column, bool linewise)
    {
        if (target.Items.Count == 0 || columns.Length == 0)
        {
            yield break;
        }
        int firstRow = Math.Clamp(Math.Min(anchorRow, row), 0, target.Items.Count - 1);
        int lastRow = Math.Clamp(Math.Max(anchorRow, row), 0, target.Items.Count - 1);
        int firstColumn = linewise ? 0 : Math.Clamp(Math.Min(anchorColumn, column), 0, columns.Length - 1);
        int lastColumn = linewise ? columns.Length - 1 : Math.Clamp(Math.Max(anchorColumn, column), 0, columns.Length - 1);
        for (int currentRow = firstRow; currentRow <= lastRow; currentRow++)
        {
            for (int currentColumn = firstColumn; currentColumn <= lastColumn; currentColumn++)
            {
                yield return (currentRow, currentColumn);
            }
        }
    }

    private static string? YankTextObject(string value, char target, bool around, int count)
    {
        var document = new TextDocument(value);
        return VimTextObjects.Find(document, 0, target, around, count) is { } range
            ? document.GetText(range.Start, range.End - range.Start)
            : null;
    }

    private static string? YankCharacter(string value, char command, string character, int repeat)
    {
        if (character.Length == 0)
        {
            return null;
        }
        bool forward = command is 'f' or 't';
        int direction = forward ? 1 : -1;
        int current = forward ? 0 : value.Length;
        int remaining = repeat;
        int target = -1;
        while (remaining > 0)
        {
            int next = current + direction;
            while (next >= 0 && next < value.Length &&
                !value.AsSpan(next).StartsWith(character, StringComparison.CurrentCultureIgnoreCase))
            {
                next += direction;
            }
            if (next < 0 || next >= value.Length)
            {
                return null;
            }
            target = next;
            current = next;
            remaining--;
        }
        int start = forward ? 0 : command == 'T' ? target + character.Length : target;
        int end = forward ? command == 't' ? target : target + character.Length : value.Length;
        return end > start ? value[start..end] : null;
    }

    private static string? YankMatchingBracket(string value)
    {
        var document = new TextDocument(value);
        for (int start = 0; start < document.TextLength; start++)
        {
            if (document.GetCharAt(start) is not ('(' or '[' or '{' or ')' or ']' or '}'))
            {
                continue;
            }
            if (VimTextObjects.FindMatchingBracket(document, start) is { } target)
            {
                int first = Math.Min(start, target);
                return document.GetText(first, Math.Abs(target - start) + 1);
            }
        }
        return null;
    }

    private bool TryCopyToClipboard(string text)
    {
        if (WpfWorkbenchInteraction.TryCopyText(text))
        {
            return true;
        }
        Feedback = "Could not access the clipboard. Try again.";
        return false;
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
