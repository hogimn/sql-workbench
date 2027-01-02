using System.Windows;
using System.Windows.Input;
using SqlWorkbench.Connections;
using SqlWorkbench.Explorer;
using SqlWorkbench.Help;
using SqlWorkbench.Plans;
using SqlWorkbench.Queries;

namespace SqlWorkbench.Editor;

internal readonly record struct EditorKeyboardInput(
    Key Key,
    Key SystemKey,
    ModifierKeys Modifiers,
    EditorTab? Editor,
    bool IsSqlEditorFocused);

internal sealed class EditorKeyboardCoordinator(
    EditorTabsViewModel editorTabs,
    EditorTabViewHost editorTabViewHost,
    EditorTabCloseCoordinator editorTabCloseCoordinator,
    ConnectionCoordinator connectionCoordinator,
    SqlCompletionCoordinator completionCoordinator,
    QueryRunCommands queryRunCommands,
    ExecutionPlanCommands executionPlanCommands,
    WorkbenchShortcuts shortcuts,
    ExplorerFocusCoordinator explorerFocusCoordinator)
{
    public async Task HandlePreviewKeyAsync(KeyEventArgs e, EditorTab? editor, ModifierKeys modifiers)
    {
        bool editorFocused = editor?.Sql.IsKeyboardFocusWithin == true;
        Key shortcutKey = WorkbenchShortcuts.EffectiveKey(e);
        if (editor?.Results.IsKeyboardFocusWithin == true && editor.Results.HandleResultsShortcut(shortcutKey, modifiers, shortcuts))
        {
            explorerFocusCoordinator.CancelPendingWindowCommand();
            e.Handled = true;
            return;
        }
        if (explorerFocusCoordinator.HandleShortcut(shortcutKey, modifiers))
        {
            e.Handled = true;
            return;
        }
        if (explorerFocusCoordinator.HandleWindowCommand(editor, editorFocused, e.Key, modifiers))
        {
            e.Handled = true;
            return;
        }
        if (editorFocused && editor is { IsRenaming: false })
        {
            if (TryHandleVimKey(editor, e.Key, modifiers))
            {
                e.Handled = true;
                return;
            }
            if (shortcuts.Matches(ShortcutAction.Complete, shortcutKey, modifiers))
            {
                e.Handled = true;
                await completionCoordinator.ShowAsync(editor);
                return;
            }
        }

        if (editor is { IsRenaming: false } &&
            IsRunShortcut(shortcutKey, modifiers))
        {
            e.Handled = true;
            await HandleAsync(new EditorKeyboardInput(shortcutKey, e.SystemKey, modifiers, editor, editorFocused));
            return;
        }

        e.Handled = await HandleAsync(new EditorKeyboardInput(shortcutKey, e.SystemKey, modifiers, editor, editorFocused));
    }

    private static bool TryHandleVimKey(EditorTab editor, Key key, ModifierKeys modifiers)
    {
        if (!editor.Vim.IsEnabled)
        {
            return false;
        }
        if (VimEditorMode.IsEscapeShortcut(key, modifiers))
        {
            if (editor.ExecutionState.IsRunning)
            {
                editor.CancelOperation();
                return true;
            }
            if (editor.Completion is { } completion)
            {
                completion.Close();
                return true;
            }
        }
        if (key == Key.O && modifiers == ModifierKeys.Control && !editor.Vim.IsSearching)
        {
            editor.InvalidateCompletion();
        }

        return editor.Completion == null && editor.Vim.HandleKey(key, modifiers);
    }

    public async Task<bool> HandleAsync(EditorKeyboardInput input)
    {
        EditorTab? editor = input.Editor;
        Key key = input.Key == Key.System ? input.SystemKey : input.Key;
        if (editor?.IsRenaming == true)
        {
            return false;
        }

        if (shortcuts.Matches(ShortcutAction.Open, key, input.Modifiers))
        {
            editorTabs.OpenScriptCommand.Execute(null);
            return true;
        }

        if (editor == null)
        {
            return false;
        }

        if (shortcuts.Matches(ShortcutAction.Rename, key, input.Modifiers) && !editorTabCloseCoordinator.IsClosing)
        {
            editor.Rename(editorTabViewHost.SaveWorkspace);
            return true;
        }

        bool saveAs = shortcuts.Matches(ShortcutAction.SaveAs, key, input.Modifiers);
        if (saveAs || shortcuts.Matches(ShortcutAction.Save, key, input.Modifiers))
        {
            if (editor.ViewModel is { } tab)
            {
                editorTabs.SaveScriptForTab(tab, saveAs);
            }
            return true;
        }

        bool collectStatistics = shortcuts.Matches(ShortcutAction.RunWithStats, key, input.Modifiers);
        if (IsRunShortcut(key, input.Modifiers))
        {
            FocusEditorIfSelected(editor);
            try
            {
                await RunStatementAsync(editor, collectStatistics, input.IsSqlEditorFocused);
            }
            finally
            {
                QueueFocusEditorIfSelected(editor);
            }
            return true;
        }

        if (input.IsSqlEditorFocused && shortcuts.Matches(ShortcutAction.RunScript, key, input.Modifiers))
        {
            await queryRunCommands.RunAsync(editor, SqlRunMode.Script);
            return true;
        }

        if (input.IsSqlEditorFocused && shortcuts.Matches(ShortcutAction.Format, key, input.Modifiers))
        {
            editor.FormatSql();
            return true;
        }

        if (input.IsSqlEditorFocused && shortcuts.Matches(ShortcutAction.Explain, key, input.Modifiers))
        {
            await executionPlanCommands.ExplainAsync(editor);
            return true;
        }

        if (input.Key == Key.Escape && editor.ExecutionState.IsRunning)
        {
            editor.CancelOperation();
            return true;
        }

        return false;
    }

    private void FocusEditorIfSelected(EditorTab editor)
    {
        if (editorTabViewHost.SelectedEditor != editor)
        {
            return;
        }

        Window? window = Window.GetWindow(editor.Sql);
        window?.Activate();
        editor.Sql.TextArea.Focus();
    }

    private void QueueFocusEditorIfSelected(EditorTab editor) =>
        _ = editor.Sql.Dispatcher.InvokeAsync(() =>
        {
            bool planWindowIsVisible = Window.GetWindow(editor.Sql)?.OwnedWindows
                .OfType<ExecutionPlanWindow>().Any(window => window.IsVisible) == true;
            if (!planWindowIsVisible)
            {
                FocusEditorIfSelected(editor);
            }
        },
            System.Windows.Threading.DispatcherPriority.Input);

    private bool IsRunShortcut(Key key, ModifierKeys modifiers) =>
        shortcuts.Matches(ShortcutAction.Run, key, modifiers) ||
        shortcuts.Matches(ShortcutAction.RunWithStats, key, modifiers);

    private async Task RunStatementAsync(EditorTab editor, bool collectStatistics, bool fromSqlEditor)
    {
        if (editorTabCloseCoordinator.IsClosing || editor.Database.IsConnecting)
        {
            return;
        }

        if (fromSqlEditor)
        {
            editor.Vim.ReturnToNormalMode();
        }

        if (editor.Database.Current == null)
        {
            Profile? savedProfile = connectionCoordinator.FindSavedProfile(editor.Database.Profile);
            if (savedProfile == null)
            {
                editor.Results.Feedback = "Choose a saved database connection for this tab.";
                return;
            }

            await connectionCoordinator.ConnectSavedProfileAsync(editor, savedProfile);
            Profile? connectedProfile = editor.Database.Current?.Profile;
            bool connectedToRequestedProfile =
                connectedProfile?.HasSameNameAndCredentialsTarget(savedProfile) == true;
            if (editorTabCloseCoordinator.IsClosing || editorTabViewHost.SelectedEditor != editor ||
                !connectedToRequestedProfile)
            {
                return;
            }
        }

        SqlRunMode mode = collectStatistics ? SqlRunMode.StatementWithStatistics : SqlRunMode.Statement;
        await queryRunCommands.RunAsync(editor, mode);
    }

}
