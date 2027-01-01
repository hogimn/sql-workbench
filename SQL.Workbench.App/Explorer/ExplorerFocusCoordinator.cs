using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SqlWorkbench.Editor;
using SqlWorkbench.Help;

namespace SqlWorkbench.Explorer;

internal sealed class ExplorerFocusCoordinator(
    FrameworkElement explorerPane,
    ListBox objects,
    TextBox objectFilter,
    StackPanel vimSearchBar,
    Label vimSearchPrompt,
    TextBox vimSearchInput,
    TextBlock vimSearchStatus,
    WorkbenchShortcuts shortcuts,
    Func<string, bool>? copyToClipboard = null,
    VimRegisterStore? registerStore = null)
{
    private readonly ExplorerObjectListNavigator listNavigator =
        new(objects, objectFilter, vimSearchBar, vimSearchPrompt, vimSearchInput, vimSearchStatus,
            copyToClipboard, registerStore);
    private EditorTab? pendingVimWindowCommand;
    private Action? restorePreviousLocation;

    public bool IsFocused => explorerPane.IsKeyboardFocusWithin;
    internal string RegisterText => listNavigator.RegisterText;

    public bool HandleShortcut(Key key, ModifierKeys modifiers)
    {
        if (!IsFocused)
        {
            return false;
        }

        if (shortcuts.Matches(ShortcutAction.FindExplorerObject, key, modifiers))
        {
            pendingVimWindowCommand = null;
            listNavigator.CancelVimSearch();
            listNavigator.BeginFilterSearch();
            return true;
        }

        if (vimSearchInput.IsKeyboardFocusWithin && modifiers == ModifierKeys.None && key is (Key.Enter or Key.Escape))
        {
            pendingVimWindowCommand = null;
            if (listNavigator.CompleteSearch(accept: key == Key.Enter))
            {
                objects.Focus();
            }
            return true;
        }

        if (objectFilter.IsKeyboardFocusWithin && modifiers == ModifierKeys.None && key is (Key.Enter or Key.Escape))
        {
            pendingVimWindowCommand = null;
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
        bool canNavigateExplorerList = editor?.Vim.IsEnabled == true && objects.IsKeyboardFocusWithin;
        if (!canLeaveEditor && !canLeaveResults && !canLeaveExplorer)
        {
            pendingVimWindowCommand = null;
            return false;
        }

        if (key == Key.W && modifiers == ModifierKeys.Control)
        {
            pendingVimWindowCommand = editor;
            return true;
        }
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift)
        {
            return false;
        }
        if (pendingVimWindowCommand == null)
        {
            if (canNavigateExplorerList)
            {
                return listNavigator.HandleKey(key, modifiers);
            }
            return canLeaveResults && editor!.Results.HandleVimKey(key, modifiers);
        }

        bool sameTab = ReferenceEquals(pendingVimWindowCommand, editor);
        pendingVimWindowCommand = null;
        if (!sameTab || modifiers is not (ModifierKeys.None or ModifierKeys.Shift or ModifierKeys.Control))
        {
            return false;
        }
        if (canLeaveExplorer && key is (Key.L or Key.Right))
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

    public void CancelPendingWindowCommand() => pendingVimWindowCommand = null;

    public void FocusObjects(Action restoreLocation)
    {
        restorePreviousLocation = restoreLocation;
        if (objects.SelectedIndex < 0 && objects.Items.Count > 0)
        {
            objects.SelectedIndex = 0;
        }
        objects.Focus();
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
            FocusObjects(() =>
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
        FocusObjects(() =>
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
}
