using SqlWorkbench.Connections;

namespace SqlWorkbench;

public partial class MainWindow
{
    IConnectionTab? IConnectionCoordinatorView.ActiveEditor => ActiveEditor;
    IReadOnlyList<IConnectionTab> IConnectionCoordinatorView.OpenEditors => OpenEditorTabs;
    bool IConnectionCoordinatorView.IsClosingTabs => editorTabCloseCoordinator.IsClosing;
    bool IConnectionCoordinatorView.IsWindowLoaded => IsLoaded;
    IConnectionTab IConnectionCoordinatorView.AddEditorTab() => AddTab();
    bool IConnectionCoordinatorView.IsEditorOpen(IConnectionTab editor) => editor is EditorTab tab && IsOpenEditor(tab);
    string IConnectionCoordinatorView.UniqueTabTitle(string title, IConnectionTab? excluded) =>
        editorTabViewHost.UniqueTabTitle(title, excluded as EditorTab);
    void IConnectionCoordinatorView.UpdateConnectionControls() => UpdateConnectionControls();
    Task IConnectionCoordinatorView.RefreshExplorerAsync() => RefreshExplorerAsync();
    void IConnectionCoordinatorView.SaveWorkspace() => SaveWorkspace();
    void IConnectionCoordinatorView.ReportStatus(string message) => viewModel.Status = message;
}
