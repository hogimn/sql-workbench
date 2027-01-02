using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.Editor;
using SqlWorkbench.Help;

namespace SqlWorkbench.Explorer;

internal sealed class ExplorerFocusCoordinator
{
    private readonly FrameworkElement explorerPane;
    private readonly ListBox objects;
    private readonly ListBox queryObjects;
    private readonly DataGrid columns;
    private readonly TextBox objectFilter;
    private readonly StackPanel vimSearchBar;
    private readonly Label vimSearchPrompt;
    private readonly TextBox vimSearchInput;
    private readonly TextBlock vimSearchStatus;
    private readonly WorkbenchShortcuts shortcuts;
    private readonly ExplorerObjectListNavigator listNavigator;
    private readonly ExplorerObjectListNavigator queryListNavigator;
    private readonly VimDataGridNavigator columnsNavigator;
    private EditorTab? pendingVimWindowCommand;
    private int pendingVimWindowCount;
    private Action? restorePreviousLocation;
    private bool lastFocusedQueryList;
    private bool lastFocusedColumnGrid;

    public ExplorerFocusCoordinator(FrameworkElement explorerPane, ListBox objects, ListBox queryObjects, DataGrid columns,
        TextBox objectFilter, StackPanel vimSearchBar, Label vimSearchPrompt, TextBox vimSearchInput,
        TextBlock vimSearchStatus, WorkbenchShortcuts shortcuts, Func<string, bool>? copyToClipboard = null,
        VimRegisterStore? registerStore = null)
    {
        this.explorerPane = explorerPane;
        this.objects = objects;
        this.queryObjects = queryObjects;
        this.columns = columns;
        this.objectFilter = objectFilter;
        this.vimSearchBar = vimSearchBar;
        this.vimSearchPrompt = vimSearchPrompt;
        this.vimSearchInput = vimSearchInput;
        this.vimSearchStatus = vimSearchStatus;
        this.shortcuts = shortcuts;
        listNavigator = new ExplorerObjectListNavigator(objects, objectFilter, vimSearchBar, vimSearchPrompt,
            vimSearchInput, vimSearchStatus, copyToClipboard, registerStore);
        queryListNavigator = new ExplorerObjectListNavigator(queryObjects, objectFilter, vimSearchBar, vimSearchPrompt,
            vimSearchInput, vimSearchStatus, copyToClipboard, registerStore);
        columnsNavigator = new VimDataGridNavigator(columns, ColumnCellText, vimSearchBar, vimSearchPrompt,
            vimSearchInput, vimSearchStatus, copyToClipboard, registerStore);
        columns.PreviewTextInput += (_, args) => columnsNavigator.HandleCharacterInput(args);
        objects.GotKeyboardFocus += (_, _) =>
        {
            lastFocusedQueryList = false;
            lastFocusedColumnGrid = false;
        };
        queryObjects.GotKeyboardFocus += (_, _) =>
        {
            lastFocusedQueryList = true;
            lastFocusedColumnGrid = false;
        };
        columns.GotKeyboardFocus += (_, _) =>
        {
            lastFocusedQueryList = false;
            lastFocusedColumnGrid = true;
        };
    }

    public bool IsFocused => explorerPane.IsKeyboardFocusWithin;
    internal string RegisterText => lastFocusedColumnGrid ? columnsNavigator.RegisterText : ActiveListNavigator.RegisterText;

    private ExplorerObjectListNavigator ActiveListNavigator => lastFocusedQueryList ? queryListNavigator : listNavigator;
    private bool IsObjectListFocused => objects.IsKeyboardFocusWithin;
    private bool IsQueryListFocused => queryObjects.IsKeyboardFocusWithin;
    private bool IsColumnsGridFocused => columns.IsKeyboardFocusWithin;
    private bool IsExplorerNavigationTargetFocused => IsObjectListFocused || IsQueryListFocused || IsColumnsGridFocused;

    public bool HandleShortcut(Key key, ModifierKeys modifiers)
    {
        if (!IsFocused)
        {
            return false;
        }

        if (shortcuts.Matches(ShortcutAction.FindExplorerObject, key, modifiers))
        {
            CancelPendingWindowCommand();
            listNavigator.CancelVimSearch();
            queryListNavigator.CancelVimSearch();
            columnsNavigator.CloseSearch();
            listNavigator.BeginFilterSearch();
            return true;
        }

        if (vimSearchInput.IsKeyboardFocusWithin && modifiers == ModifierKeys.None && key is (Key.Enter or Key.Escape))
        {
            CancelPendingWindowCommand();
            bool completed = lastFocusedColumnGrid
                ? columnsNavigator.CompleteSearch(accept: key == Key.Enter)
                : ActiveListNavigator.CompleteSearch(accept: key == Key.Enter);
            if (completed)
            {
                FocusRememberedLocation();
            }
            return true;
        }

        if (objectFilter.IsKeyboardFocusWithin && modifiers == ModifierKeys.None && key is (Key.Enter or Key.Escape))
        {
            CancelPendingWindowCommand();
            listNavigator.CompleteFilterSearch(accept: key == Key.Enter);
            if (objects.SelectedIndex < 0 && objects.Items.Count > 0)
            {
                objects.SelectedIndex = 0;
            }
            objects.Focus();
            return true;
        }

        return false;
    }

    public bool HandleWindowCommand(EditorTab? editor, bool editorFocused, Key key, ModifierKeys modifiers)
    {
        bool canLeaveEditor = editorFocused && editor is { IsRenaming: false, Completion: null }
            && editor.Vim.IsNormal && !editor.Vim.IsSearching;
        bool canLeaveResults = editor?.Vim.IsEnabled == true && editor.Results.HasVimFocus;
        bool canLeaveExplorer = editor?.Vim.IsEnabled == true && IsFocused;
        bool canNavigateExplorer = editor?.Vim.IsEnabled == true && IsExplorerNavigationTargetFocused;
        if (!canLeaveEditor && !canLeaveResults && !canLeaveExplorer)
        {
            CancelPendingWindowCommand();
            return false;
        }

        if (key == Key.W && modifiers == ModifierKeys.Control)
        {
            pendingVimWindowCommand = editor;
            pendingVimWindowCount = 0;
            return true;
        }
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift)
        {
            return false;
        }
        char pendingCountDigit = VimEditorMode.ReadCommand(key, shift: false);
        if (pendingVimWindowCommand != null && ReferenceEquals(pendingVimWindowCommand, editor) &&
            modifiers == ModifierKeys.None && pendingCountDigit is >= '0' and <= '9')
        {
            pendingVimWindowCount = Math.Min(1_000_000, pendingVimWindowCount * 10 + pendingCountDigit - '0');
            return true;
        }
        if (pendingVimWindowCommand == null)
        {
            if (IsObjectListFocused || IsQueryListFocused)
            {
                return ActiveListNavigator.HandleKey(key, modifiers);
            }
            if (IsColumnsGridFocused)
            {
                return columnsNavigator.HandleKey(key, modifiers);
            }
            return canLeaveResults && editor!.Results.HandleVimKey(key, modifiers);
        }

        bool sameTab = ReferenceEquals(pendingVimWindowCommand, editor);
        pendingVimWindowCommand = null;
        int repeatAfterWindowCommand = pendingVimWindowCount;
        pendingVimWindowCount = 0;
        if (!sameTab || modifiers is not (ModifierKeys.None or ModifierKeys.Shift or ModifierKeys.Control))
        {
            return false;
        }
        if (canNavigateExplorer && modifiers == ModifierKeys.None && lastFocusedColumnGrid &&
            key is (Key.K or Key.Up))
        {
            FocusQueryObjects();
            return true;
        }
        if (canNavigateExplorer && modifiers == ModifierKeys.None && lastFocusedQueryList &&
            key is (Key.J or Key.Down))
        {
            FocusColumns();
            return true;
        }
        if (canNavigateExplorer && modifiers == ModifierKeys.None && lastFocusedQueryList &&
            key is (Key.K or Key.Up))
        {
            FocusObjects();
            return true;
        }
        if (canNavigateExplorer && modifiers == ModifierKeys.None && !lastFocusedQueryList && !lastFocusedColumnGrid &&
            key is (Key.J or Key.Down))
        {
            FocusQueryObjects();
            return true;
        }
        char windowCommand = VimEditorMode.ReadCommand(key, modifiers == ModifierKeys.Shift);
        if (modifiers == ModifierKeys.Shift && windowCommand is ('<' or '>'))
        {
            int repeatBeforeWindowCommand = TakeVimCount(editor, canLeaveResults);
            int repeat = repeatAfterWindowCommand > 0 ? repeatAfterWindowCommand : repeatBeforeWindowCommand;
            int direction = windowCommand == '>' ? repeat : -repeat;
            if (canLeaveExplorer)
            {
                AdjustExplorerWidth(direction);
            }
            else if (canLeaveEditor)
            {
                AdjustExplorerWidth(-direction);
            }
            else if (canLeaveResults && editor!.Results.HasVisibleDiffDetails)
            {
                editor.Results.AdjustVimWidth(direction);
            }
            return true;
        }
        if (modifiers == ModifierKeys.Shift && windowCommand == '|')
        {
            _ = TakeVimCount(editor, canLeaveResults);
            if (canLeaveExplorer)
            {
                MaximizeExplorerWidth();
            }
            else if (canLeaveEditor)
            {
                MinimizeExplorerWidth();
            }
            else if (canLeaveResults && editor!.Results.HasVisibleDiffDetails)
            {
                editor.Results.MaximizeVimWidth();
            }
            return true;
        }
        if (modifiers == ModifierKeys.None && windowCommand == '=')
        {
            _ = TakeVimCount(editor, canLeaveResults);
            if (canLeaveExplorer)
            {
                EqualizeExplorerWidths();
            }
            else if (canLeaveEditor)
            {
                EqualizeExplorerWidths();
            }
            else if (canLeaveResults && editor!.Results.HasVisibleDiffDetails)
            {
                editor.Results.EqualizeVimWidths();
            }
            return true;
        }
        if (canLeaveExplorer && IsColumnsGridFocused && key is (Key.K or Key.Up))
        {
            FocusQueryObjects();
        }
        else if (canLeaveExplorer && IsQueryListFocused && key is (Key.H or Key.Left))
        {
            FocusObjects();
        }
        else if (canLeaveExplorer && key is (Key.H or Key.Left or Key.L or Key.Right))
        {
            ReturnToPreviousLocation();
        }
        else if (canLeaveEditor && key is (Key.H or Key.Left))
        {
            FocusExplorer(editor!, canLeaveEditor);
        }
        else if (canLeaveResults && editor!.Results.HasDiffDetailsFocus && key is (Key.H or Key.Left))
        {
            editor.Results.RememberVimCell();
            editor.Results.FocusResultGrid();
        }
        else if (canLeaveResults && !editor!.Results.HasDiffDetailsFocus && key is (Key.H or Key.Left))
        {
            FocusExplorer(editor, fromEditor: false);
        }
        else if (canLeaveEditor && key is (Key.J or Key.Down))
        {
            editor!.Results.FocusLastVimGrid();
        }
        else if (canLeaveResults && key is (Key.K or Key.Up))
        {
            editor!.Results.RememberVimCell();
            editor.Sql.TextArea.Focus();
        }
        else if (canLeaveResults && !editor!.Results.HasDiffDetailsFocus && key is (Key.J or Key.Down or Key.L or Key.Right))
        {
            editor.Results.FocusDiffDetails();
        }
        return true;
    }

    private void AdjustExplorerWidth(int characterColumns)
    {
        if (characterColumns == 0 || !TryGetExplorerSplit(out ColumnDefinition column,
                out double maximumWidth, out _))
        {
            return;
        }

        double currentWidth = column.ActualWidth > 0 ? column.ActualWidth : column.Width.Value;
        double step = Math.Max(8, objects.FontSize * 0.75);
        double nextWidth = Math.Clamp(currentWidth + characterColumns * step, column.MinWidth, maximumWidth);
        column.Width = new GridLength(nextWidth);
    }

    private void MaximizeExplorerWidth()
    {
        if (TryGetExplorerSplit(out ColumnDefinition column, out double maximumWidth, out _))
        {
            column.Width = new GridLength(maximumWidth);
        }
    }

    private void MinimizeExplorerWidth()
    {
        if (TryGetExplorerSplit(out ColumnDefinition column, out _, out _))
        {
            column.Width = new GridLength(column.MinWidth);
        }
    }

    private void EqualizeExplorerWidths()
    {
        if (TryGetExplorerSplit(out ColumnDefinition column, out _, out double equalWidth))
        {
            column.Width = new GridLength(equalWidth);
        }
    }

    private bool TryGetExplorerSplit(out ColumnDefinition column, out double maximumWidth, out double equalWidth)
    {
        column = null!;
        maximumWidth = equalWidth = 0;
        if (explorerPane.Parent is not Grid layout)
        {
            return false;
        }

        int index = Grid.GetColumn(explorerPane);
        if (index >= layout.ColumnDefinitions.Count)
        {
            return false;
        }

        column = layout.ColumnDefinitions[index];
        double fixedWidth = 0;
        double followingMinimumWidth = 0;
        for (int next = index + 1; next < layout.ColumnDefinitions.Count; next++)
        {
            ColumnDefinition following = layout.ColumnDefinitions[next];
            if (following.Width.IsAbsolute)
            {
                fixedWidth += following.Width.Value;
            }
            else
            {
                followingMinimumWidth += following.MinWidth;
            }
        }

        double availableWidth = layout.ActualWidth - fixedWidth;
        maximumWidth = Math.Max(column.MinWidth, availableWidth - followingMinimumWidth);
        equalWidth = Math.Clamp(availableWidth / 2, column.MinWidth, maximumWidth);
        return true;
    }

    private int TakeVimCount(EditorTab? editor, bool canLeaveResults)
    {
        if (IsColumnsGridFocused)
        {
            return columnsNavigator.TakeVimCount();
        }
        if (IsObjectListFocused || IsQueryListFocused)
        {
            return ActiveListNavigator.TakeVimCount();
        }
        if (canLeaveResults && editor != null)
        {
            return editor.Results.TakeVimCount();
        }
        return editor?.Sql.IsKeyboardFocusWithin == true ? editor.Vim.TakeCount() : 1;
    }

    public void CancelPendingWindowCommand()
    {
        pendingVimWindowCommand = null;
        pendingVimWindowCount = 0;
    }

    public void FocusObjects(Action restoreLocation)
    {
        restorePreviousLocation = restoreLocation;
        FocusObjects();
    }

    private void FocusObjects() => FocusList(objects);

    private void FocusQueryObjects() => FocusList(queryObjects);

    private void FocusColumns() => columnsNavigator.Focus();

    private static string ColumnCellText(object item, DataGridColumn column) => item switch
    {
        ColumnInfo info when column.SortMemberPath == nameof(ColumnInfo.Name) => info.Name,
        ColumnInfo info when column.SortMemberPath == nameof(ColumnInfo.Type) => info.Type,
        _ => item.ToString() ?? ""
    };

    private void FocusRememberedLocation()
    {
        if (lastFocusedColumnGrid)
        {
            FocusColumns();
        }
        else if (lastFocusedQueryList)
        {
            FocusQueryObjects();
        }
        else
        {
            FocusObjects();
        }
    }

    private static void FocusList(ListBox list)
    {
        if (list.SelectedIndex < 0 && list.Items.Count > 0)
        {
            list.SelectedIndex = 0;
        }
        list.Focus();
    }

    public bool ReturnToPreviousLocation()
    {
        if (!IsFocused)
        {
            return false;
        }

        Action? restore = restorePreviousLocation;
        restorePreviousLocation = null;
        restore?.Invoke();
        return true;
    }

    private void FocusExplorer(EditorTab editor, bool fromEditor)
    {
        var previousFocus = Keyboard.FocusedElement;
        if (fromEditor)
        {
            FocusExplorerList(() =>
            {
                if (previousFocus?.Focus() != true)
                {
                    editor.Sql.TextArea.Focus();
                }
            });
            return;
        }

        bool wasDiffDetailsFocused = editor.Results.HasDiffDetailsFocus;
        editor.Results.RememberVimCell();
        FocusExplorerList(() =>
        {
            if (previousFocus?.Focus() != true)
            {
                if (wasDiffDetailsFocused)
                {
                    editor.Results.FocusDiffDetails();
                }
                else
                {
                    editor.Results.FocusVimGrid();
                }
            }
        });
    }

    private void FocusExplorerList(Action restoreLocation)
    {
        restorePreviousLocation = restoreLocation;
        FocusRememberedLocation();
    }
}
