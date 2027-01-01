namespace SqlWorkbench;

public partial class MainWindow
{
    private WorkspaceSession WorkspaceSession => workspaceCoordinator.Session;

    private void RestoreWorkspace()
    {
        try
        {
            var state = workspaceCoordinator.Load();
            shortcuts.Load(WorkspaceSession.ShortcutOverrides);
            ApplyTheme(WorkspaceSession.PreferredDarkMode ?? WorkbenchTheme.IsDark);
            foreach (var document in state.Documents ?? [])
            {
                var editor = AddTab(document.Text, document.ConnectionProfile);
                editor.ViewModel!.SetScriptFile(document.Path, document.Stamp, document.Modified ? null : document.Text);
                editor.ViewModel.SetCustomTitle(document.Title);
            }
        }
        catch (Exception error)
        {
            viewModel.Status = $"Could not restore the workspace. {error.Message}";
        }
        if (viewModel.EditorTabs.Tabs.Count == 0)
        {
            AddTab();
        }
    }

    private bool SaveWorkspace(bool closingWindow = false)
    {
        if (!workspaceInitialized)
        {
            return true;
        }
        WorkspaceSaveResult result = workspaceCoordinator.Save(CaptureWorkspace(), closingWindow);
        if (result.Message != null)
        {
            viewModel.Status = result.Message;
        }
        return result.MayContinue;
    }

    private WorkspaceState CaptureWorkspace()
    {
        var documents = OpenEditorTabs.Select(editor =>
            new ScriptDocument(editor.ViewModel!.SqlText, editor.ViewModel.FilePath, editor.ViewModel.FileLastWriteTime,
                editor.ViewModel.IsModified, editor.ViewModel.CustomTitle, editor.Database.Profile)).ToArray();
        return WorkspaceSession.Capture(documents);
    }
}
