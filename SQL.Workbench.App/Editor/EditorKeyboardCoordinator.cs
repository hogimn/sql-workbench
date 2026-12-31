using System.Windows.Input;
using SqlWorkbench.Connections;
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
    ExecutionPlanCommands executionPlanCommands)
{
    private EditorTab? pendingVimWindowCommand;
    private static ModifierKeys ControlShift => ModifierKeys.Control | ModifierKeys.Shift;

    public async Task HandlePreviewKeyAsync(KeyEventArgs e, EditorTab? editor, ModifierKeys modifiers)
    {
        bool editorFocused = editor?.Sql.IsKeyboardFocusWithin == true;
        if (HandleVimWindowCommand(editor, editorFocused, e.Key, modifiers))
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
            if (e.Key == Key.Space && modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
                await completionCoordinator.ShowAsync(editor);
                return;
            }
        }

        e.Handled = await HandleAsync(new EditorKeyboardInput(e.Key, e.SystemKey, modifiers, editor, editorFocused));
    }

    private bool HandleVimWindowCommand(EditorTab? editor, bool editorFocused, Key key, ModifierKeys modifiers)
    {
        bool canLeaveEditor = editorFocused && editor is { IsRenaming: false, Completion: null }
            && editor.Vim.IsNormal && !editor.Vim.IsSearching;
        bool canLeaveResults = editor?.Vim.IsEnabled == true && editor.Results.HasVimFocus;
        if (!canLeaveEditor && !canLeaveResults)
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
            return canLeaveResults && editor!.Results.HandleVimKey(key, modifiers);
        }

        bool sameTab = ReferenceEquals(pendingVimWindowCommand, editor);
        pendingVimWindowCommand = null;
        if (!sameTab || modifiers is not (ModifierKeys.None or ModifierKeys.Shift or ModifierKeys.Control))
        {
            return false;
        }
        if (canLeaveEditor && key is (Key.J or Key.Down))
        {
            editor!.Results.FocusVimGrid();
        }
        else if (canLeaveResults && !editor!.Results.HasDiffDetailsFocus && key is (Key.J or Key.Down or Key.L or Key.Right))
        {
            editor.Results.FocusDiffDetails();
        }
        else if (canLeaveResults && editor!.Results.HasDiffDetailsFocus && key is (Key.K or Key.Up or Key.H or Key.Left))
        {
            editor.Results.RememberVimCell();
            editor.Results.FocusVimGrid();
        }
        else if (canLeaveResults && key is (Key.K or Key.Up))
        {
            editor!.Results.RememberVimCell();
            editor.Sql.TextArea.Focus();
        }
        return true;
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
        if (editor?.IsRenaming == true)
        {
            return false;
        }

        if (input.Key == Key.O && input.Modifiers == ModifierKeys.Control)
        {
            editorTabs.OpenScriptCommand.Execute(null);
            return true;
        }

        if (editor == null)
        {
            return false;
        }

        if (input.Key == Key.F2 && input.Modifiers == ModifierKeys.None && !editorTabCloseCoordinator.IsClosing)
        {
            editor.Rename(editorTabViewHost.SaveWorkspace);
            return true;
        }

        if (input.Key == Key.S && IsControlOrControlShift(input.Modifiers))
        {
            if (editor.ViewModel is { } tab)
            {
                editorTabs.SaveScriptForTab(tab, saveAs: input.Modifiers == ControlShift);
            }
            return true;
        }

        if (input.Key == Key.Enter && IsControlOrControlShift(input.Modifiers))
        {
            await RunStatementAsync(editor, collectStatistics: input.Modifiers == ControlShift);
            return true;
        }

        if (IsRunScriptShortcut(input) && input.IsSqlEditorFocused)
        {
            await queryRunCommands.RunAsync(editor, SqlRunMode.Script);
            return true;
        }

        if (input.Key == Key.F && input.Modifiers == ControlShift && input.IsSqlEditorFocused)
        {
            editor.FormatSql();
            return true;
        }

        if (input.Key == Key.F7 && input.Modifiers == ModifierKeys.None && input.IsSqlEditorFocused)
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

    private async Task RunStatementAsync(EditorTab editor, bool collectStatistics)
    {
        if (editorTabCloseCoordinator.IsClosing || editor.Database.IsConnecting)
        {
            return;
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

    private static bool IsRunScriptShortcut(EditorKeyboardInput input) =>
        input.Modifiers == ModifierKeys.Alt &&
        (input.Key == Key.X || input.Key == Key.System && input.SystemKey == Key.X);

    private static bool IsControlOrControlShift(ModifierKeys modifiers) =>
        modifiers == ModifierKeys.Control || modifiers == ControlShift;
}
