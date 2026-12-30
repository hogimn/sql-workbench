namespace SqlWorkbench.Editor;

internal interface IEditorTabViewHost
{
    EditorTab? SelectedEditor { get; }
    EditorTabViewModel CreateEditorTab(string sql, Profile? profile, bool inheritConnection);
    void FocusEditor(EditorTabViewModel tab);
    void RenameTab(EditorTabViewModel? tab);
    Task<IReadOnlyList<EditorTabViewModel>> CloseTabsAsync(
        IReadOnlyList<EditorTabViewModel> tabs,
        EditorTabViewModel? keep);
    void SaveWorkspace();
}
