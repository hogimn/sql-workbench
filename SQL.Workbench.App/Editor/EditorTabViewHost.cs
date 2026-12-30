using System.Collections.Specialized;
using System.Windows.Controls;

namespace SqlWorkbench.Editor;

internal sealed class EditorTabViewHost(
    Func<TabControl> getTabs,
    Func<string, Profile?, bool, EditorTabViewModel> createEditorTab,
    Func<EditorTab[], EditorTab?, Task<IReadOnlyList<EditorTabViewModel>>> closeEditors,
    Action saveWorkspace) : IEditorTabViewHost
{
    private readonly Dictionary<EditorTabViewModel, EditorTab> editorsByViewModel = [];
    private TabControl Tabs => getTabs();

    public EditorTab? SelectedEditor => (Tabs.SelectedItem as TabItem)?.Tag as EditorTab;
    public EditorTab[] OpenEditors => [.. editorsByViewModel.Values];

    public string UniqueTabTitle(string title, EditorTab? excluded = null)
    {
        var used = OpenEditors.Where(editor => editor != excluded).Select(editor => editor.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        string candidate = title;
        for (int suffix = 1; used.Contains(candidate); suffix++)
        {
            candidate = $"{title} {suffix}";
        }
        return candidate;
    }

    public EditorTab Get(EditorTabViewModel viewModel) => editorsByViewModel[viewModel];

    public EditorTab[] GetAll(IEnumerable<EditorTabViewModel> viewModels) => [.. viewModels.Select(Get)];

    public bool Contains(EditorTab editor) => editorsByViewModel.ContainsValue(editor);

    public void Register(EditorTabViewModel viewModel, EditorTab editor) => editorsByViewModel.Add(viewModel, editor);

    public void Synchronize(NotifyCollectionChangedEventArgs change)
    {
        switch (change.Action)
        {
            case NotifyCollectionChangedAction.Add:
                Insert(change.NewItems, change.NewStartingIndex);
                break;
            case NotifyCollectionChangedAction.Remove:
                Remove(change.OldItems);
                break;
            case NotifyCollectionChangedAction.Replace:
                Remove(change.OldItems);
                Insert(change.NewItems, change.NewStartingIndex);
                break;
            case NotifyCollectionChangedAction.Move:
                Move(change.OldItems, change.NewStartingIndex);
                break;
            case NotifyCollectionChangedAction.Reset:
                Tabs.Items.Clear();
                editorsByViewModel.Clear();
                break;
        }
    }

    public void Select(EditorTabViewModel? viewModel)
    {
        Tabs.SelectedItem = viewModel != null && editorsByViewModel.TryGetValue(viewModel, out EditorTab? editor)
            ? editor.Tab
            : null;
    }

    public EditorTabViewModel CreateEditorTab(string sql, Profile? profile, bool inheritConnection) =>
        createEditorTab(sql, profile, inheritConnection);

    public void FocusEditor(EditorTabViewModel tab) => Get(tab).Sql.Focus();

    public void RenameTab(EditorTabViewModel? tab)
    {
        if (tab == null)
        {
            return;
        }

        EditorTab editor = Get(tab);
        Select(tab);
        editor.Rename(saveWorkspace);
    }

    public Task<IReadOnlyList<EditorTabViewModel>> CloseTabsAsync(
        IReadOnlyList<EditorTabViewModel> tabs,
        EditorTabViewModel? keep)
    {
        EditorTab[] editorsToClose = GetAll(tabs);
        EditorTab? editorToKeep = keep == null ? null : Get(keep);
        if (editorsToClose is [{ IsRenaming: true }])
        {
            return Task.FromResult<IReadOnlyList<EditorTabViewModel>>([]);
        }

        return closeEditors(editorsToClose, editorToKeep);
    }

    public void SaveWorkspace() => saveWorkspace();

    private void Insert(System.Collections.IList? viewModels, int index)
    {
        if (viewModels == null)
        {
            return;
        }

        foreach (EditorTabViewModel viewModel in viewModels)
        {
            Tabs.Items.Insert(index++, Get(viewModel).Tab);
        }
    }

    private void Remove(System.Collections.IList? viewModels)
    {
        foreach (EditorTabViewModel viewModel in viewModels?.OfType<EditorTabViewModel>() ?? [])
        {
            if (editorsByViewModel.Remove(viewModel, out EditorTab? editor))
            {
                Tabs.Items.Remove(editor.Tab);
            }
        }
    }

    private void Move(System.Collections.IList? viewModels, int newIndex)
    {
        if (viewModels == null)
        {
            return;
        }

        EditorTab[] editors = [.. viewModels.OfType<EditorTabViewModel>().Select(Get)];
        foreach (EditorTab editor in editors)
        {
            Tabs.Items.Remove(editor.Tab);
        }

        foreach (EditorTab editor in editors)
        {
            Tabs.Items.Insert(newIndex++, editor.Tab);
        }
    }
}
