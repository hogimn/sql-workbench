using System.Windows.Controls;
using System.Windows.Input;
using System.Windows;
using ICSharpCode.AvalonEdit.Document;
using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.Editor;
using SqlWorkbench.Mvvm;
using SqlWorkbench.QueryEditing;

namespace SqlWorkbench.Explorer;

internal sealed class ExplorerObjectListNavigator
{
    private readonly ListBox objects;
    private readonly TextBox objectFilter;
    private readonly StackPanel vimSearchBar;
    private readonly Label vimSearchPrompt;
    private readonly TextBox vimSearchInput;
    private readonly TextBlock vimSearchStatus;
    private readonly VimReadOnlyCopyController copyController;
    private string searchTerm = "";
    private int searchDirection = 1;
    private int count;
    private bool pendingG;
    private char pendingCharacter;
    private int characterCount;
    private bool searchActive;
    private object? searchOriginItem;
    private int searchOriginIndex;
    private int searchPromptDirection = 1;
    private int searchPromptCount = 1;
    private bool filterSearchActive;
    private string previousFilter = "";
    private object? filterSearchOriginItem;
    private int filterSearchOriginIndex;
    private readonly List<ListLocation> jumps = [];
    private int jumpIndex = -1;
    private int currentIndex = -1;

    public string RegisterText => copyController.RegisterText;

    public ExplorerObjectListNavigator(ListBox objects, TextBox objectFilter, StackPanel vimSearchBar,
        Label vimSearchPrompt, TextBox vimSearchInput, TextBlock vimSearchStatus,
        Func<string, bool>? copyToClipboard = null, VimRegisterStore? registerStore = null)
    {
        this.objects = objects;
        this.objectFilter = objectFilter;
        this.vimSearchBar = vimSearchBar;
        this.vimSearchPrompt = vimSearchPrompt;
        this.vimSearchInput = vimSearchInput;
        this.vimSearchStatus = vimSearchStatus;
        objects.PreviewTextInput += HandleCharacterInput;
        copyController = new VimReadOnlyCopyController(CurrentPosition,
            YankMotion, YankVisual, ShowVisualSelection, copyToClipboard ?? WpfWorkbenchInteraction.TryCopyText,
            registerStore);
    }

    public void BeginFilterSearch()
    {
        copyController.CancelSelection();
        if (!filterSearchActive)
        {
            previousFilter = objectFilter.Text;
            filterSearchOriginItem = objects.SelectedItem;
            filterSearchOriginIndex = objects.SelectedIndex;
            filterSearchActive = true;
        }
        objectFilter.Focus();
        objectFilter.SelectAll();
    }

    public void CompleteFilterSearch(bool accept)
    {
        if (!filterSearchActive)
        {
            return;
        }
        if (!accept)
        {
            objectFilter.Text = previousFilter;
            int oldIndex = objects.Items.IndexOf(filterSearchOriginItem);
            int restoreIndex = oldIndex >= 0 ? oldIndex : filterSearchOriginIndex;
            if (restoreIndex >= 0 && restoreIndex < objects.Items.Count)
            {
                Select(restoreIndex);
            }
        }
        filterSearchActive = false;
    }

    public void BeginSearch(int direction = 1, int repeat = 1)
    {
        if (!searchActive)
        {
            searchOriginItem = objects.SelectedItem;
            searchOriginIndex = objects.SelectedIndex;
            searchActive = true;
        }
        searchPromptDirection = direction;
        searchPromptCount = Math.Max(1, repeat);
        ResetMotion();
        vimSearchPrompt.Content = direction > 0 ? "/" : "?";
        vimSearchStatus.Text = "";
        vimSearchInput.Text = searchTerm;
        vimSearchBar.Visibility = Visibility.Visible;
        vimSearchInput.Focus();
        vimSearchInput.SelectAll();
    }

    public bool CompleteSearch(bool accept)
    {
        if (!searchActive)
        {
            return true;
        }

        if (!accept)
        {
            RestoreSearchOrigin();
            CloseSearch();
            return true;
        }

        string requested = vimSearchInput.Text;
        if (requested.Length == 0)
        {
            CloseSearch();
            return true;
        }

        int origin = objects.Items.IndexOf(searchOriginItem);
        if (origin < 0)
        {
            origin = searchPromptDirection > 0 ? -1 : objects.Items.Count;
        }
        if (!Find(requested, searchPromptDirection, origin, searchPromptCount, recordJump: true,
                jumpOrigin: new ListLocation(objectFilter.Text, searchOriginItem, searchOriginIndex)))
        {
            vimSearchStatus.Text = "No matching objects.";
            vimSearchInput.Focus();
            return false;
        }
        searchTerm = requested;
        searchDirection = searchPromptDirection;
        CloseSearch();
        return true;
    }

    private void RestoreSearchOrigin()
    {
        int oldIndex = objects.Items.IndexOf(searchOriginItem);
        int restoreIndex = oldIndex >= 0 ? oldIndex : searchOriginIndex;
        if (restoreIndex >= 0 && restoreIndex < objects.Items.Count)
        {
            Select(restoreIndex);
        }
    }

    private void CloseSearch()
    {
        searchActive = false;
        vimSearchBar.Visibility = Visibility.Collapsed;
    }

    public void CancelVimSearch()
    {
        if (searchActive)
        {
            CompleteSearch(accept: false);
        }
    }

    public bool HandleKey(Key key, ModifierKeys modifiers)
    {
        if (!objects.IsKeyboardFocusWithin)
        {
            return false;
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
        bool wasPendingG = pendingG;
        ResetMotion();
        if (command == 'g' && !wasPendingG)
        {
            count = repeatCount;
            pendingG = true;
            return true;
        }
        if (wasPendingG && command != 'g')
        {
            return true;
        }
        if (command is 'n' or 'N')
        {
            if (searchTerm.Length > 0)
            {
                int origin = objects.SelectedIndex;
                Find(searchTerm, command == 'N' ? -searchDirection : searchDirection,
                    origin, Math.Max(1, repeatCount), recordJump: true);
            }
            return true;
        }
        if (command is '/' or '?')
        {
            BeginSearch(command == '/' ? 1 : -1, repeatCount);
            return true;
        }
        if (command is 'f' or 'F' or 't' or 'T')
        {
            pendingCharacter = command;
            characterCount = Math.Max(1, repeatCount);
            return true;
        }
        return Move(command, key, repeatCount);
    }

    public int TakeVimCount()
    {
        int repeat = count;
        ResetMotion();
        return Math.Max(1, repeat);
    }

    public void HandleCharacterInput(object? sender, TextCompositionEventArgs e)
    {
        if (copyController.HandleCharacterInput(e))
        {
            return;
        }
        if (pendingCharacter == '\0')
        {
            return;
        }

        char command = pendingCharacter;
        int repeat = characterCount;
        pendingCharacter = '\0';
        characterCount = 0;
        e.Handled = true;
        if (e.Text.Length == 0 || objects.Items.Count == 0)
        {
            return;
        }

        int direction = command is 'f' or 't' ? 1 : -1;
        int row = objects.SelectedIndex;
        int remaining = repeat;
        for (int step = 1; step < objects.Items.Count; step++)
        {
            int candidate = (row + direction * step + objects.Items.Count) % objects.Items.Count;
            if (!ItemText(objects.Items[candidate]).Contains(e.Text, StringComparison.CurrentCultureIgnoreCase) || --remaining > 0)
            {
                continue;
            }

            if (command is 't' or 'T')
            {
                candidate = (candidate - direction + objects.Items.Count) % objects.Items.Count;
            }
            Select(candidate, recordJump: true);
            return;
        }
    }

    private bool Move(char command, Key key, int repeat)
    {
        bool recognized = command is 'h' or 'j' or 'k' or 'l' or 'w' or 'b' or 'e' or '0' or '^' or '$' or 'g' or 'G' or '%'
            || key is Key.Home or Key.End or Key.PageDown or Key.PageUp;
        if (!recognized)
        {
            return false;
        }
        if (objects.Items.Count == 0)
        {
            return true;
        }

        int current = objects.SelectedIndex;
        if (current < 0)
        {
            current = command is 'k' or 'b' || key is Key.End or Key.PageUp
                ? objects.Items.Count - 1 : 0;
        }
        int last = objects.Items.Count - 1;
        int amount = Math.Max(1, repeat);
        int target = command switch
        {
            'j' or 'w' or 'e' => (int)Math.Min(last, (long)current + amount),
            'k' or 'b' => Math.Max(0, current - amount),
            'G' when repeat == 0 => last,
            'G' or 'g' => Math.Min(last, amount - 1),
            '%' when repeat is >= 1 and <= 100 => (int)(((long)objects.Items.Count * repeat + 99) / 100) - 1,
            _ => current
        };

        if (key == Key.End)
        {
            target = last;
        }
        else if (key == Key.Home)
        {
            target = 0;
        }
        else if (command is '$' or '0' or '^')
        {
            target = current;
        }
        else if (key == Key.PageDown)
        {
            target = (int)Math.Min(last, (long)current + (long)PageRows() * amount);
        }
        else if (key == Key.PageUp)
        {
            target = Math.Max(0, current - PageRows() * amount);
        }
        else if (command is 'h' or 'l')
        {
            target = current;
        }

        bool jump = command is 'g' or 'G' || command == '%' && repeat is >= 1 and <= 100;
        Select(target, jump);
        return true;
    }

    private bool HandleControl(Key key, int repeat)
    {
        if (key is Key.F or Key.B or Key.D or Key.U)
        {
            if (objects.Items.Count > 0)
            {
                int current = Math.Max(0, objects.SelectedIndex);
                int distance = key is Key.D or Key.U ? Math.Max(1, PageRows() / 2) : PageRows();
                int target = (int)Math.Clamp(current + (long)(key is Key.F or Key.D ? distance : -distance) * repeat,
                    0, objects.Items.Count - 1);
                Select(target);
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

    private int PageRows()
    {
        var row = objects.ItemContainerGenerator.ContainerFromIndex(Math.Max(0, objects.SelectedIndex)) as ListBoxItem;
        double height = row is { ActualHeight: > 0 } ? row.ActualHeight : 24;
        return Math.Max(1, (int)(objects.ActualHeight / height) - 1);
    }

    private bool Find(string text, int direction, int origin, int repeat, bool recordJump,
        ListLocation? jumpOrigin = null)
    {
        if (text.Length == 0 || objects.Items.Count == 0)
        {
            return false;
        }

        int count = objects.Items.Count;
        int index = origin;
        var matches = new List<int>();
        for (int checkedItems = 0; checkedItems < count; checkedItems++)
        {
            index = (index + direction + count) % count;
            if (ItemText(objects.Items[index]).Contains(text, StringComparison.CurrentCultureIgnoreCase))
            {
                matches.Add(index);
            }
        }
        if (matches.Count == 0)
        {
            return false;
        }
        Select(matches[(Math.Max(1, repeat) - 1) % matches.Count], recordJump, jumpOrigin);
        return true;
    }

    private void Select(int index, bool recordJump = false, ListLocation? jumpOrigin = null)
    {
        if (index < 0 || index >= objects.Items.Count)
        {
            return;
        }

        currentIndex = index;
        if (recordJump)
        {
            RecordJump(jumpOrigin ?? CurrentLocation(objects.SelectedIndex),
                new ListLocation(objectFilter.Text, objects.Items[index], index));
        }
        objects.SelectedIndex = index;
        objects.ScrollIntoView(objects.Items[index]);
        copyController.PositionChanged();
    }

    private VimRegister? YankMotion(VimYankRequest request)
    {
        int row = objects.SelectedIndex;
        if (row < 0 || row >= objects.Items.Count)
        {
            return null;
        }

        if (request.Kind == VimYankKind.TextObject)
        {
            return CharacterRegister(YankTextObject(ItemText(objects.Items[row]), request.TextObject,
                request.Around, request.Count));
        }
        if (request.Kind == VimYankKind.Line)
        {
            return LineRegister(CopyRows(row, Math.Min(objects.Items.Count - 1, row + request.Count - 1)));
        }
        if (request.Command is 'f' or 'F' or 't' or 'T')
        {
            return CharacterRegister(YankCharacter(ItemText(objects.Items[row]), request.Command,
                request.Character, request.Count));
        }

        int target = request.Command switch
        {
            'j' or 'w' or 'e' => (int)Math.Min(objects.Items.Count - 1, (long)row + request.Count),
            'k' or 'b' => Math.Max(0, row - request.Count),
            'G' => objects.Items.Count - 1,
            _ => row
        };
        return LineRegister(CopyRows(Math.Min(row, target), Math.Max(row, target)));
    }

    private VimRegister? YankVisual(VimReadOnlyVisualSelection selection) =>
        selection.Row >= 0 && selection.Row < objects.Items.Count
            ? LineRegister(CopyRows(selection.Row, selection.Row))
            : null;

    private static VimRegister? CharacterRegister(string? text) => text == null ? null : new VimRegister(text, Linewise: false);
    private static VimRegister LineRegister(string text) => new(text, Linewise: true);

    private void ShowVisualSelection(VimReadOnlyVisualSelection? selection)
    {
        if (selection == null)
        {
            objects.SelectedIndex = currentIndex >= 0 && currentIndex < objects.Items.Count ? currentIndex : -1;
            return;
        }

        int row = selection.Value.Row;
        if (row >= 0 && row < objects.Items.Count)
        {
            objects.SelectedIndex = row;
            objects.ScrollIntoView(objects.Items[row]);
        }
    }

    private (int Row, int Column) CurrentPosition()
    {
        if (!copyController.IsVisual && objects.SelectedIndex >= 0)
        {
            currentIndex = objects.SelectedIndex;
        }
        return (currentIndex, 0);
    }

    private string CopyRows(int first, int last)
    {
        if (objects.Items.Count == 0)
        {
            return "";
        }
        first = Math.Clamp(first, 0, objects.Items.Count - 1);
        last = Math.Clamp(last, first, objects.Items.Count - 1);
        return string.Join(Environment.NewLine,
            Enumerable.Range(first, last - first + 1).Select(index => ItemText(objects.Items[index])));
    }

    private static string? YankTextObject(string value, char target, bool around, int repeat)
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

    private void MoveJump(int distance)
    {
        int direction = Math.Sign(distance);
        int remaining = Math.Abs(distance);
        for (int index = jumpIndex + direction; index >= 0 && index < jumps.Count; index += direction)
        {
            if (--remaining == 0)
            {
                jumpIndex = index;
                ListLocation location = jumps[index];
                if (objectFilter.Text != location.Filter)
                {
                    objectFilter.Text = location.Filter;
                }
                if (objects.Items.Count == 0)
                {
                    return;
                }
                int target = objects.Items.IndexOf(location.Item);
                Select(target >= 0 ? target : Math.Clamp(location.Index, 0, objects.Items.Count - 1));
                return;
            }
        }
    }

    private ListLocation CurrentLocation(int index) => new(objectFilter.Text,
        index >= 0 && index < objects.Items.Count ? objects.Items[index] : null, index);

    private void RecordJump(ListLocation origin, ListLocation target)
    {
        if (origin == target)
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
            jumps.RemoveAt(0);
        }
        jumpIndex = jumps.Count - 1;
    }

    private static string ItemText(object? item) => item switch
    {
        DatabaseObject databaseObject => databaseObject.Name,
        SqlObjectReference reference => reference.Label,
        ListBoxItem listBoxItem => listBoxItem.Content?.ToString() ?? "",
        _ => item?.ToString() ?? ""
    };

    private void ResetMotion()
    {
        count = 0;
        pendingG = false;
        pendingCharacter = '\0';
        characterCount = 0;
    }

    private readonly record struct ListLocation(string Filter, object? Item, int Index);
}
