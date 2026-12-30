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
    QueryRunCommands queryRunCommands,
    ExecutionPlanCommands executionPlanCommands)
{
    private static ModifierKeys ControlShift => ModifierKeys.Control | ModifierKeys.Shift;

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
