namespace SqlWorkbench;

public partial class MainWindow
{
    private void ToggleTheme()
    {
        bool dark = !WorkbenchTheme.IsDark;
        ApplyTheme(dark);
        WorkspaceSession.SetPreferredDarkMode(dark);
        SaveWorkspace();
    }

    private void AdjustEditorZoom(int change) => editorZoomCoordinator.Adjust(change);

    private void ApplyTheme(bool dark)
    {
        if (dark != WorkbenchTheme.IsDark)
        {
            WorkbenchTheme.Apply(dark);
        }
        viewModel.ShowTheme(dark);
        foreach (EditorTab editor in OpenEditorTabs)
        {
            editor.SetTheme();
        }
    }

    private void SetVimModeEnabled(bool enabled)
    {
        WorkspaceSession.SetVimModeEnabled(enabled);
        viewModel.ShowVimMode(enabled);
        foreach (var editor in OpenEditorTabs)
        {
            editor.Vim.SetEnabled(enabled);
        }
        SaveWorkspace();
    }
}
