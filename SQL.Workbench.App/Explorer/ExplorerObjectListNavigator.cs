using System.Windows.Controls;
using System.Windows.Input;
using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.Editor;

namespace SqlWorkbench.Explorer;

internal sealed class ExplorerObjectListNavigator
{
    private readonly ListBox objects;
    private readonly TextBox searchInput;
    private string searchTerm = "";
    private int searchDirection = 1;
    private int count;
    private bool pendingG;
    private char pendingCharacter;
    private int characterCount;
    private bool searchActive;
    private string previousFilter = "";
    private object? searchOriginItem;
    private int searchOriginIndex;
    private int searchPromptDirection = 1;
    private int searchPromptCount = 1;
    private readonly List<ListLocation> jumps = [];
    private int jumpIndex = -1;

    public ExplorerObjectListNavigator(ListBox objects, TextBox searchInput)
    {
        this.objects = objects;
        this.searchInput = searchInput;
        objects.PreviewTextInput += HandleCharacterInput;
    }

    public void BeginSearch(int direction = 1, int repeat = 1)
    {
        if (!searchActive)
        {
            previousFilter = searchInput.Text;
            searchOriginItem = objects.SelectedItem;
            searchOriginIndex = objects.SelectedIndex;
            searchActive = true;
        }
        searchPromptDirection = direction;
        searchPromptCount = Math.Max(1, repeat);
        ResetMotion();
        searchInput.Focus();
        searchInput.SelectAll();
    }

    public void CompleteSearch(bool accept)
    {
        if (!searchActive)
        {
            return;
        }

        if (!accept)
        {
            searchInput.Text = previousFilter;
            int oldIndex = objects.Items.IndexOf(searchOriginItem);
            if (oldIndex >= 0)
            {
                Select(oldIndex);
            }
            searchActive = false;
            return;
        }

        searchTerm = searchInput.Text;
        searchDirection = searchPromptDirection;
        searchActive = false;
        var jumpOrigin = new ListLocation(previousFilter, searchOriginItem, searchOriginIndex);
        int origin = objects.Items.IndexOf(searchOriginItem);
        if (origin < 0)
        {
            origin = searchDirection > 0 ? -1 : objects.Items.Count;
        }
        if (searchTerm.Length > 0)
        {
            Find(searchTerm, searchDirection, origin, searchPromptCount, recordJump: true, jumpOrigin: jumpOrigin);
        }
        else if (origin >= 0 && origin < objects.Items.Count)
        {
            Select(origin);
        }
    }

    public bool HandleKey(Key key, ModifierKeys modifiers)
    {
        if (!objects.IsKeyboardFocusWithin)
        {
            return false;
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

    public void HandleCharacterInput(object? sender, TextCompositionEventArgs e)
    {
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

        if (recordJump)
        {
            RecordJump(jumpOrigin ?? CurrentLocation(objects.SelectedIndex),
                new ListLocation(searchInput.Text, objects.Items[index], index));
        }
        objects.SelectedIndex = index;
        objects.ScrollIntoView(objects.Items[index]);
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
                if (searchInput.Text != location.Filter)
                {
                    searchInput.Text = location.Filter;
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

    private ListLocation CurrentLocation(int index) => new(searchInput.Text,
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
