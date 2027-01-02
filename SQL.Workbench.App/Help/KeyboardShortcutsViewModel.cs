using System.Collections.ObjectModel;
using System.Windows.Input;
using SqlWorkbench.Mvvm;

namespace SqlWorkbench.Help;

internal sealed class KeyboardShortcutsViewModel : ViewModelBase
{
    private static readonly ShortcutEntry[] FixedEntries =
    [
        new("Workspace", "F1", "Open keyboard shortcuts."),
        new("SQL", "Esc", "Cancel the current query or operation."),
        new("Vim", "Ctrl+W then H / Left", "Move from the SQL editor to Database explorer, from the result grid to Database explorer, or from the diff grid to the result grid."),
        new("Vim", "Ctrl+W then L / Right", "Return from Database explorer to the previous panel, or move from the result grid to the diff grid."),
        new("Vim", "Ctrl+W then J / Down", "Move from the SQL editor to the last focused result grid."),
        new("Vim", "Ctrl+W then K / Up", "Move from either result grid to the SQL editor."),
        new("Vim", "Ctrl+W then > / < / | / =", "Resize the Explorer/editor split or the result/compare split. Add a count before or after Ctrl+W to change several character columns at once."),
        new("Vim", "j/k, gg/G, /, n/N", "Navigate and search the Database explorer table and view list."),
        new("Vim", "Ctrl+V, y/yy, yiw/yaw, p/P", "The yank register is shared across the editor, result grid and explorer. Paste in the SQL editor; prefix a yank with \"+ to copy to the clipboard."),
        new("Database explorer", "Enter / Esc", "Leave table and view search and return to the object list."),
        new("Editor and grids", "Ctrl+plus / Ctrl+minus", "Increase or decrease the font size of the focused editor or grid."),
        new("Grids", "Ctrl+C", "Copy the selected cells.")
    ];

    private readonly WorkbenchShortcuts bindings;
    private readonly ShortcutEntry[] allEntries;
    private ShortcutEntry? selectedEntry;
    private ShortcutEntry? editingEntry;
    private string searchText = "";
    private string status = "Select an app shortcut and press F2 to edit.";

    public ObservableCollection<ShortcutEntry> Entries { get; } = [];
    public RelayCommand ResetSelectedCommand { get; }
    public RelayCommand RestoreAllDefaultsCommand { get; }
    public RelayCommand SaveCommand { get; }
    public event Action<bool>? CloseRequested;

    public string SearchText
    {
        get => searchText;
        set
        {
            if (Set(ref searchText, value))
            {
                EndShortcutEdit();
                RefreshEntries();
            }
        }
    }

    public ShortcutEntry? SelectedEntry
    {
        get => selectedEntry;
        set
        {
            if (!Set(ref selectedEntry, value))
            {
                return;
            }

            if (editingEntry != null && !ReferenceEquals(editingEntry, value))
            {
                EndShortcutEdit();
            }
            ResetSelectedCommand.NotifyCanExecuteChanged();
        }
    }

    public string Status
    {
        get => status;
        private set => Set(ref status, value);
    }

    public bool IsEditing => editingEntry != null;

    public KeyboardShortcutsViewModel(WorkbenchShortcuts bindings)
    {
        this.bindings = bindings;
        ShortcutEntry[] configurableEntries = [.. WorkbenchShortcuts.Definitions.Select(definition =>
            new ShortcutEntry(definition.Scope switch
            {
                ShortcutScope.Results => "Result area",
                ShortcutScope.Explorer => "Database explorer",
                _ => definition.Scope.ToString()
            },
                bindings.Display(definition.Id), definition.Label, definition.Id))];
        allEntries = [.. FixedEntries.Concat(configurableEntries).OrderBy(entry => entry.Area)];

        ResetSelectedCommand = new RelayCommand(ResetSelected, () => SelectedEntry?.IsEditable == true);
        RestoreAllDefaultsCommand = new RelayCommand(RestoreAllDefaults);
        SaveCommand = new RelayCommand(() => CloseRequested?.Invoke(true));
        RefreshEntries();
    }

    internal bool BeginSelectedShortcutEdit()
    {
        if (SelectedEntry is not { IsEditable: true } entry)
        {
            Status = "This shortcut is fixed.";
            return false;
        }

        editingEntry = entry;
        entry.IsEditing = true;
        Raise(nameof(IsEditing));
        Status = "Press the new key combination, or Esc to cancel the edit.";
        return true;
    }

    internal bool CaptureShortcut(Key key, ModifierKeys modifiers, bool isRepeat)
    {
        if (editingEntry == null)
        {
            return false;
        }
        if (key == Key.Tab)
        {
            EndShortcutEdit();
            return false;
        }

        if (key == Key.Escape && modifiers == ModifierKeys.None)
        {
            EndShortcutEdit();
            return true;
        }
        if (isRepeat || key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift)
        {
            return true;
        }

        ApplyShortcut(new ShortcutKey(key, modifiers));
        return true;
    }

    internal bool ApplyShortcut(ShortcutKey key)
    {
        if (editingEntry?.Id is not { } action)
        {
            return false;
        }
        if (bindings.Assign(action, key) is { } error)
        {
            Status = error;
            return false;
        }

        EndShortcutEdit();
        RefreshEntries("Shortcut updated. Save to apply.");
        return true;
    }

    private void ResetSelected()
    {
        if (SelectedEntry?.Id is not { } action)
        {
            return;
        }

        EndShortcutEdit();
        string? error = bindings.Reset(action);
        RefreshEntries(error ?? "Shortcut reset. Save to apply.");
    }

    private void RestoreAllDefaults()
    {
        EndShortcutEdit();
        bindings.ResetAll();
        RefreshEntries("Defaults restored. Save to apply.");
    }

    private void RefreshEntries(string? message = null)
    {
        foreach (var entry in allEntries.Where(entry => entry.Id.HasValue))
        {
            entry.Keys = bindings.Display(entry.Id!.Value);
        }

        string search = SearchText.Trim();
        var visibleEntries = allEntries.Where(entry =>
            entry.Area.Contains(search, StringComparison.OrdinalIgnoreCase) ||
            entry.Keys.Contains(search, StringComparison.OrdinalIgnoreCase) ||
            entry.Action.Contains(search, StringComparison.OrdinalIgnoreCase)).ToArray();

        Entries.Clear();
        foreach (var entry in visibleEntries)
        {
            Entries.Add(entry);
        }

        if (SelectedEntry != null && !visibleEntries.Contains(SelectedEntry))
        {
            SelectedEntry = null;
        }
        ResetSelectedCommand.NotifyCanExecuteChanged();
        if (message != null)
        {
            Status = message;
        }
    }

    private void EndShortcutEdit()
    {
        if (editingEntry == null)
        {
            return;
        }

        editingEntry.IsEditing = false;
        editingEntry = null;
        Raise(nameof(IsEditing));
        Status = "Select a shortcut and press F2 to edit.";
    }
}

internal sealed class ShortcutEntry(string area, string keys, string action, ShortcutAction? id = null) : ViewModelBase
{
    private string keys = keys;
    private bool isEditing;

    public string Area { get; } = area;
    public string Action { get; } = action;
    public ShortcutAction? Id { get; } = id;
    public bool IsEditable => Id.HasValue;

    public bool IsEditing
    {
        get => isEditing;
        set => Set(ref isEditing, value);
    }

    public string Keys
    {
        get => keys;
        set => Set(ref keys, value);
    }
}
