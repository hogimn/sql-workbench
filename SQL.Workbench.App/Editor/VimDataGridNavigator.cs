using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ICSharpCode.AvalonEdit.Document;
using SqlWorkbench.Mvvm;

namespace SqlWorkbench.Editor;

internal sealed class VimDataGridNavigator
{
    private readonly DataGrid grid;
    private readonly Func<object, DataGridColumn, string> cellText;
    private readonly StackPanel searchBar;
    private readonly Label searchPrompt;
    private readonly TextBox searchInput;
    private readonly TextBlock searchStatus;
    private readonly Action<DataGrid?>? setSearchOwner;
    private readonly VimReadOnlyCopyController copyController;
    private DataGridCellInfo lastCell;
    private DataGridCellInfo searchOrigin;
    private string searchTerm = "";
    private int searchDirection = 1;
    private int promptDirection = 1;
    private int promptCount = 1;
    private int count;
    private bool pendingG;
    private char pendingCharacter;
    private int characterCount;
    private bool searchActive;
    private readonly List<DataGridCellInfo> jumps = [];
    private int jumpIndex = -1;

    public VimDataGridNavigator(DataGrid grid, Func<object, DataGridColumn, string> cellText,
        StackPanel searchBar, Label searchPrompt, TextBox searchInput, TextBlock searchStatus,
        Func<string, bool>? copyToClipboard = null, VimRegisterStore? registerStore = null,
        Action<DataGrid?>? setSearchOwner = null)
    {
        this.grid = grid;
        this.cellText = cellText;
        this.searchBar = searchBar;
        this.searchPrompt = searchPrompt;
        this.searchInput = searchInput;
        this.searchStatus = searchStatus;
        this.setSearchOwner = setSearchOwner;
        copyController = new VimReadOnlyCopyController(CurrentPosition, YankMotion, YankVisual,
            ShowVisualSelection, copyToClipboard ?? WpfWorkbenchInteraction.TryCopyText, registerStore);
    }

    public string RegisterText => copyController.RegisterText;
    public bool IsSearchFocused => searchActive && searchInput.IsKeyboardFocusWithin;

    public int TakeVimCount()
    {
        int repeat = count;
        ResetMotion();
        return Math.Max(1, repeat);
    }

    public void Focus()
    {
        DataGridColumn[] columns = VisibleColumns();
        if (grid.Items.Count == 0 || columns.Length == 0)
        {
            grid.Focus();
            return;
        }

        var (row, column) = CellPosition(lastCell.IsValid ? lastCell : grid.CurrentCell, columns);
        if (row < 0 || column < 0)
        {
            (row, column) = CellPosition(grid.CurrentCell, columns);
        }
        SelectCell(row < 0 ? 0 : row, columns[column < 0 ? 0 : column]);
    }

    public void RememberCell()
    {
        lastCell = searchOrigin.IsValid ? searchOrigin : grid.CurrentCell;
        copyController.CancelSelection();
        ResetMotion();
        CloseSearch();
    }

    public bool HandleKey(Key key, ModifierKeys modifiers)
    {
        if (IsSearchFocused && VimEditorMode.IsEscapeShortcut(key, modifiers))
        {
            return CompleteSearch(accept: false);
        }
        if (IsSearchFocused && key == Key.Enter && modifiers == ModifierKeys.None)
        {
            return CompleteSearch(accept: true);
        }
        if (copyController.HandleKey(key, modifiers))
        {
            ResetMotion();
            return true;
        }
        if (VimEditorMode.IsEscapeShortcut(key, modifiers))
        {
            ResetMotion();
            return true;
        }
        if (key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl)
        {
            return false;
        }
        if (pendingCharacter != '\0' && modifiers is (ModifierKeys.None or ModifierKeys.Shift))
        {
            return false;
        }
        if (modifiers == ModifierKeys.Control)
        {
            int repeat = Math.Max(1, count);
            ResetMotion();
            return HandleControl(key, repeat);
        }
        if (modifiers is not (ModifierKeys.None or ModifierKeys.Shift))
        {
            ResetMotion();
            return false;
        }

        char command = VimEditorMode.ReadCommand(key, modifiers == ModifierKeys.Shift);
        if (command is >= '1' and <= '9' || command == '0' && count > 0)
        {
            count = Math.Min(1_000_000, count * 10 + command - '0');
            return true;
        }

        int repeatCount = count;
        bool hasPendingG = pendingG;
        ResetMotion();
        if (command == 'g' && !hasPendingG)
        {
            count = repeatCount;
            pendingG = true;
            return true;
        }
        if (hasPendingG && command != 'g')
        {
            return true;
        }
        if (command is 'n' or 'N')
        {
            if (searchTerm.Length > 0)
            {
                FindCell(searchTerm, command == 'N' ? -searchDirection : searchDirection,
                    grid.CurrentCell, Math.Max(1, repeatCount));
            }
            return true;
        }
        if (command is '/' or '?')
        {
            BeginSearch(command == '/' ? 1 : -1, Math.Max(1, repeatCount));
            return true;
        }
        if (command is 'f' or 'F' or 't' or 'T')
        {
            pendingCharacter = command;
            characterCount = Math.Max(1, repeatCount);
            return true;
        }
        return MoveCell(command, key, repeatCount);
    }

    public bool CompleteSearch(bool accept)
    {
        if (!IsSearchFocused)
        {
            return false;
        }
        if (!accept)
        {
            lastCell = searchOrigin;
            Focus();
            CloseSearch();
            return true;
        }

        string search = searchInput.Text;
        if (search.Length == 0)
        {
            lastCell = searchOrigin;
            Focus();
            CloseSearch();
        }
        else if (FindCell(search, promptDirection, searchOrigin, promptCount))
        {
            searchTerm = search;
            searchDirection = promptDirection;
            CloseSearch();
        }
        else
        {
            searchStatus.Text = "No matching cells.";
        }
        return true;
    }

    public void CloseSearch()
    {
        if (!searchActive)
        {
            return;
        }
        searchBar.Visibility = Visibility.Collapsed;
        searchOrigin = default;
        searchActive = false;
        setSearchOwner?.Invoke(null);
    }

    public void Clear()
    {
        CloseSearch();
        searchTerm = "";
        searchDirection = 1;
        ResetPosition();
        copyController.CancelSelection();
        ResetMotion();
    }

    public void ResetPosition()
    {
        lastCell = default;
        jumps.Clear();
        jumpIndex = -1;
    }

    private void BeginSearch(int direction, int repeat)
    {
        searchActive = true;
        searchOrigin = grid.CurrentCell;
        promptDirection = direction;
        promptCount = repeat;
        searchPrompt.Content = direction > 0 ? "/" : "?";
        searchStatus.Text = "";
        searchInput.Text = searchTerm;
        setSearchOwner?.Invoke(grid);
        searchBar.Visibility = Visibility.Visible;
        searchInput.Focus();
        searchInput.SelectAll();
    }

    private void ResetMotion()
    {
        count = 0;
        pendingG = false;
        pendingCharacter = '\0';
    }

    private bool MoveCell(char command, Key key, int repeatCount)
    {
        if (command is not ('h' or 'j' or 'k' or 'l' or 'w' or 'b' or 'e' or '0' or '^' or '$' or 'g' or 'G' or '%')
            && key is not (Key.Home or Key.End or Key.PageDown or Key.PageUp))
        {
            return false;
        }
        DataGridColumn[] columns = VisibleColumns();
        if (grid.Items.Count == 0 || columns.Length == 0)
        {
            return true;
        }

        var (currentRow, currentColumn) = CellPosition(grid.CurrentCell, columns);
        int row = Math.Max(0, currentRow);
        int column = Math.Max(0, currentColumn);
        int repeat = Math.Max(1, repeatCount);
        int lastRow = grid.Items.Count - 1;
        int lastColumn = columns.Length - 1;
        bool jump = command is 'g' or 'G' || command == '%' && repeatCount is >= 1 and <= 100;
        if (jump)
        {
            row = command switch
            {
                '%' => (int)(((long)grid.Items.Count * repeatCount + 99) / 100) - 1,
                'G' when repeatCount == 0 => lastRow,
                _ => Math.Min(lastRow, repeat - 1)
            };
            column = FirstNonblankColumn(row, columns);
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
                case ('^', _): column = FirstNonblankColumn(row, columns); break;
                case ('$', _) or (_, Key.End):
                    row = (int)Math.Min(lastRow, (long)row + repeat - 1);
                    column = lastColumn;
                    break;
                case (_, Key.PageDown): row = (int)Math.Min(lastRow, row + (long)PageRows() * repeat); break;
                case (_, Key.PageUp): row = (int)Math.Max(0, row - (long)PageRows() * repeat); break;
            }
        }
        SelectCell(row, columns[column], jump);
        return true;
    }

    private int FirstNonblankColumn(int row, DataGridColumn[] columns)
    {
        if (row >= 0 && row < grid.Items.Count)
        {
            for (int index = 0; index < columns.Length; index++)
            {
                if (!string.IsNullOrWhiteSpace(cellText(grid.Items[row], columns[index])))
                {
                    return index;
                }
            }
        }
        return 0;
    }

    private int PageRows()
    {
        var row = grid.ItemContainerGenerator.ContainerFromItem(grid.CurrentCell.Item) as DataGridRow;
        double rowHeight = row is { ActualHeight: > 0 } ? row.ActualHeight : 24;
        return Math.Max(1, (int)(grid.ActualHeight / rowHeight) - 1);
    }

    private bool HandleControl(Key key, int repeat)
    {
        if (key is Key.F or Key.B or Key.D or Key.U)
        {
            DataGridColumn[] columns = VisibleColumns();
            var (row, column) = CellPosition(grid.CurrentCell, columns);
            if (row >= 0 && column >= 0)
            {
                int page = PageRows();
                long distance = (long)(key is Key.D or Key.U ? Math.Max(1, page / 2) : page) * repeat;
                int target = (int)Math.Clamp(row + (key is Key.F or Key.D ? distance : -distance), 0, grid.Items.Count - 1);
                SelectCell(target, columns[column]);
            }
            return true;
        }
        if (key is not (Key.O or Key.I))
        {
            return false;
        }
        MoveJump(key == Key.O ? -repeat : repeat);
        return true;
    }

    public void HandleCharacterInput(TextCompositionEventArgs e)
    {
        if (copyController.HandleCharacterInput(e))
        {
            return;
        }
        char command = pendingCharacter;
        if (command == '\0')
        {
            return;
        }
        ResetMotion();
        e.Handled = true;
        if (e.Text.Length == 0)
        {
            return;
        }

        DataGridColumn[] columns = VisibleColumns();
        var (row, column) = CellPosition(grid.CurrentCell, columns);
        if (row < 0 || column < 0 || grid.Items[row] is not { } item)
        {
            return;
        }
        int direction = command is 'f' or 't' ? 1 : -1;
        int remaining = characterCount;
        for (int index = column + direction; index >= 0 && index < columns.Length; index += direction)
        {
            if (cellText(item, columns[index]).Contains(e.Text, StringComparison.CurrentCultureIgnoreCase) && --remaining == 0)
            {
                SelectCell(row, columns[command is 't' or 'T' ? index - direction : index]);
                return;
            }
        }
    }

    private bool FindCell(string search, int direction, DataGridCellInfo origin, int repeat)
    {
        DataGridColumn[] columns = VisibleColumns();
        long cellCount = (long)grid.Items.Count * columns.Length;
        if (cellCount == 0)
        {
            return false;
        }

        var (row, column) = CellPosition(origin, columns);
        long position = row >= 0 && column >= 0
            ? (long)row * columns.Length + column
            : direction > 0 ? cellCount - 1 : 0;
        var matches = new List<(int Row, DataGridColumn Column)>();
        for (long checkedCells = 0; checkedCells < cellCount; checkedCells++)
        {
            position = (position + direction + cellCount) % cellCount;
            int nextRow = (int)(position / columns.Length);
            DataGridColumn nextColumn = columns[(int)(position % columns.Length)];
            if (cellText(grid.Items[nextRow], nextColumn).Contains(search, StringComparison.CurrentCultureIgnoreCase))
            {
                matches.Add((nextRow, nextColumn));
            }
        }
        if (matches.Count == 0)
        {
            return false;
        }
        var (matchRow, matchColumn) = matches[(Math.Max(1, repeat) - 1) % matches.Count];
        SelectCell(matchRow, matchColumn, recordJump: true, origin);
        return true;
    }

    private void SelectCell(int rowIndex, DataGridColumn column, bool recordJump = false, DataGridCellInfo origin = default)
    {
        if (grid.Items.Count == 0)
        {
            grid.Focus();
            return;
        }
        rowIndex = Math.Clamp(rowIndex, 0, grid.Items.Count - 1);
        var visibleColumns = VisibleColumns();
        int columnIndex = Array.IndexOf(visibleColumns, column);
        if (columnIndex < 0)
        {
            column = visibleColumns[0];
        }
        var cell = new DataGridCellInfo(grid.Items[rowIndex], column);
        if (recordJump)
        {
            RecordJump(origin.IsValid ? origin : grid.CurrentCell, cell);
        }
        grid.Focus();
        if (grid.SelectionUnit is DataGridSelectionUnit.FullRow or DataGridSelectionUnit.CellOrRowHeader)
        {
            grid.SelectedIndex = rowIndex;
        }
        grid.CurrentCell = cell;
        if (grid.SelectionUnit != DataGridSelectionUnit.FullRow)
        {
            grid.SelectedCells.Clear();
            grid.SelectedCells.Add(cell);
        }
        grid.ScrollIntoView(cell.Item, column);
        lastCell = cell;
        copyController.PositionChanged();
    }

    private (int Row, int Column) CurrentPosition() => CellPosition(grid.CurrentCell, VisibleColumns());

    private VimRegister? YankMotion(VimYankRequest request)
    {
        DataGridColumn[] columns = VisibleColumns();
        var (row, column) = CurrentPosition();
        if (row < 0 || column < 0)
        {
            return null;
        }
        string value = cellText(grid.Items[row], columns[column]);
        if (request.Kind == VimYankKind.TextObject)
        {
            return CharacterRegister(YankTextObject(value, request.TextObject, request.Around, request.Count));
        }
        if (request.Kind == VimYankKind.Line)
        {
            return LineRegister(CopyRows(row, Math.Min(grid.Items.Count - 1, row + request.Count - 1)));
        }
        if (request.Command is 'f' or 'F' or 't' or 'T')
        {
            return CharacterRegister(YankCharacter(value, request.Command, request.Character, request.Count));
        }

        int lastRow = grid.Items.Count - 1;
        int lastColumn = columns.Length - 1;
        if (request.Modifiers == ModifierKeys.Control && request.Key is Key.F or Key.B or Key.D or Key.U)
        {
            int page = PageRows();
            int distance = request.Key is Key.D or Key.U ? Math.Max(1, page / 2) : page;
            int destination = (int)Math.Clamp(row + (long)(request.Key is Key.F or Key.D ? distance : -distance) * request.Count,
                0, lastRow);
            return LineRegister(CopyRows(Math.Min(row, destination), Math.Max(row, destination)));
        }
        if (request.Key == Key.Home)
        {
            return CharacterRegister(CopyCells(row, 0, row, column, columns));
        }
        if (request.Key == Key.End)
        {
            return CharacterRegister(CopyCells(row, column, row, lastColumn, columns));
        }
        if (request.Key == Key.PageDown)
        {
            return LineRegister(CopyRows(row, (int)Math.Min(lastRow, (long)row + (long)PageRows() * request.Count)));
        }
        if (request.Key == Key.PageUp)
        {
            return LineRegister(CopyRows((int)Math.Max(0, row - (long)PageRows() * request.Count), row));
        }

        return request.Command switch
        {
            'j' => LineRegister(CopyRows(row, (int)Math.Min(lastRow, (long)row + request.Count))),
            'k' => LineRegister(CopyRows(Math.Max(0, row - request.Count), row)),
            'G' => LineRegister(CopyRows(row, lastRow)),
            'h' => CharacterRegister(CopyCells(row, Math.Max(0, column - request.Count), row, column, columns)),
            'l' => CharacterRegister(CopyCells(row, column, row,
                (int)Math.Min(lastColumn, (long)column + request.Count), columns)),
            '0' or '^' => CharacterRegister(CopyCells(row, 0, row, column, columns)),
            '$' => CharacterRegister(CopyCells(row, column, row, lastColumn, columns)),
            'w' or 'e' => CharacterRegister(YankTextObject(value, 'w', false, request.Count)),
            'b' => CharacterRegister(YankTextObject(value, 'w', false, 1)),
            '%' => CharacterRegister(YankMatchingBracket(value)),
            _ => null
        };
    }

    private VimRegister? YankVisual(VimReadOnlyVisualSelection selection)
    {
        DataGridColumn[] columns = VisibleColumns();
        if (columns.Length == 0 || grid.Items.Count == 0)
        {
            return null;
        }
        IEnumerable<(int Row, int Column)> cells = selection.Mode switch
        {
            VimReadOnlySelectionMode.Line => Enumerable.Range(
                Math.Max(0, Math.Min(selection.AnchorRow, selection.Row)),
                Math.Min(grid.Items.Count - 1, Math.Max(selection.AnchorRow, selection.Row)) -
                Math.Max(0, Math.Min(selection.AnchorRow, selection.Row)) + 1)
                .SelectMany(row => Enumerable.Range(0, columns.Length).Select(column => (row, column))),
            VimReadOnlySelectionMode.Block => Enumerable.Range(
                Math.Max(0, Math.Min(selection.AnchorRow, selection.Row)),
                Math.Min(grid.Items.Count - 1, Math.Max(selection.AnchorRow, selection.Row)) -
                Math.Max(0, Math.Min(selection.AnchorRow, selection.Row)) + 1)
                .SelectMany(row => Enumerable.Range(
                    Math.Max(0, Math.Min(selection.AnchorColumn, selection.Column)),
                    Math.Min(columns.Length - 1, Math.Max(selection.AnchorColumn, selection.Column)) -
                    Math.Max(0, Math.Min(selection.AnchorColumn, selection.Column)) + 1)
                    .Select(column => (row, column))),
            _ => CellRange(selection.AnchorRow, selection.AnchorColumn, selection.Row, selection.Column, columns.Length)
        };
        string text = CopyCells(cells, columns);
        return selection.Mode switch
        {
            VimReadOnlySelectionMode.Line => new VimRegister(text, Linewise: true),
            VimReadOnlySelectionMode.Block => new VimRegister(text, Linewise: false, Blockwise: true),
            _ => new VimRegister(text, Linewise: false)
        };
    }

    private void ShowVisualSelection(VimReadOnlyVisualSelection? selection)
    {
        DataGridColumn[] columns = VisibleColumns();
        if (grid.SelectionUnit == DataGridSelectionUnit.FullRow)
        {
            return;
        }
        grid.SelectedCells.Clear();
        IEnumerable<(int Row, int Column)> cells;
        if (selection == null)
        {
            var (row, column) = CurrentPosition();
            cells = row >= 0 && column >= 0 ? [(row, column)] : [];
        }
        else
        {
            VimReadOnlyVisualSelection value = selection.Value;
            cells = value.Mode switch
            {
                VimReadOnlySelectionMode.Line => GridRange(value.AnchorRow, 0, value.Row, columns.Length - 1, linewise: true),
                VimReadOnlySelectionMode.Block => GridRange(value.AnchorRow, value.AnchorColumn, value.Row, value.Column, linewise: false),
                _ => CellRange(value.AnchorRow, value.AnchorColumn, value.Row, value.Column, columns.Length)
            };
        }
        foreach (var (row, column) in cells)
        {
            if (row >= 0 && row < grid.Items.Count && column >= 0 && column < columns.Length)
            {
                grid.SelectedCells.Add(new DataGridCellInfo(grid.Items[row], columns[column]));
            }
        }
    }

    private string CopyRows(int first, int last)
    {
        DataGridColumn[] columns = VisibleColumns();
        return string.Join(Environment.NewLine, Enumerable.Range(first, last - first + 1)
            .Select(row => string.Join("\t", columns.Select(column => cellText(grid.Items[row], column)))));
    }

    private string CopyCells(int firstRow, int firstColumn, int lastRow, int lastColumn, DataGridColumn[] columns) =>
        CopyCells(CellRange(firstRow, firstColumn, lastRow, lastColumn, columns.Length), columns);

    private string CopyCells(IEnumerable<(int Row, int Column)> cells, DataGridColumn[] columns) =>
        string.Join(Environment.NewLine, cells.GroupBy(cell => cell.Row).OrderBy(row => row.Key)
            .Select(row => string.Join("\t", row.OrderBy(cell => cell.Column)
                .Select(cell => cellText(grid.Items[cell.Row], columns[cell.Column])))));

    private void RecordJump(DataGridCellInfo origin, DataGridCellInfo target)
    {
        if (!origin.IsValid || origin == target)
        {
            return;
        }
        jumps.RemoveRange(jumpIndex + 1, jumps.Count - jumpIndex - 1);
        if (jumps.Count == 0 || jumps[^1] != origin)
        {
            jumps.Add(origin);
        }
        jumps.Add(target);
        if (jumps.Count > 100)
        {
            jumps.RemoveRange(0, jumps.Count - 100);
        }
        jumpIndex = jumps.Count - 1;
    }

    private void MoveJump(int distance)
    {
        DataGridColumn[] columns = VisibleColumns();
        int direction = Math.Sign(distance);
        int remaining = Math.Abs(distance);
        for (int index = jumpIndex + direction; index >= 0 && index < jumps.Count; index += direction)
        {
            var (row, column) = CellPosition(jumps[index], columns);
            if (row >= 0 && column >= 0 && --remaining == 0)
            {
                jumpIndex = index;
                SelectCell(row, columns[column]);
                return;
            }
        }
    }

    private string? YankTextObject(string value, char target, bool around, int repeat)
    {
        var document = new TextDocument(value);
        return VimTextObjects.Find(document, 0, target, around, repeat) is { } range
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

    private static VimRegister? CharacterRegister(string? text) => text == null ? null : new VimRegister(text, Linewise: false);
    private static VimRegister LineRegister(string text) => new(text, Linewise: true);

    private static IEnumerable<(int Row, int Column)> CellRange(int firstRow, int firstColumn, int lastRow,
        int lastColumn, int columnCount)
    {
        int start = firstRow * columnCount + firstColumn;
        int end = lastRow * columnCount + lastColumn;
        for (int position = Math.Min(start, end); position <= Math.Max(start, end); position++)
        {
            yield return (position / columnCount, position % columnCount);
        }
    }

    private IEnumerable<(int Row, int Column)> GridRange(int anchorRow, int anchorColumn, int row, int column, bool linewise)
    {
        if (grid.Items.Count == 0 || VisibleColumns().Length == 0)
        {
            yield break;
        }
        DataGridColumn[] columns = VisibleColumns();
        int firstRow = Math.Clamp(Math.Min(anchorRow, row), 0, grid.Items.Count - 1);
        int lastRow = Math.Clamp(Math.Max(anchorRow, row), 0, grid.Items.Count - 1);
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

    internal static DataGridColumn[] VisibleColumns(DataGrid target) =>
        [.. target.Columns.Where(column => column.Visibility == Visibility.Visible).OrderBy(column => column.DisplayIndex)];

    private DataGridColumn[] VisibleColumns() => VisibleColumns(grid);

    private (int Row, int Column) CellPosition(DataGridCellInfo cell, DataGridColumn[] columns) =>
        cell.IsValid
            ? (grid.Items.IndexOf(cell.Item), Array.IndexOf(columns, cell.Column))
            : (-1, -1);
}
