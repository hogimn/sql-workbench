using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;

namespace SqlWorkbench;

public partial class MainWindow
{
    private EditorTab? ActiveEditor => editorTabViewHost.SelectedEditor;
    private EditorTab[] OpenEditorTabs => editorTabViewHost.OpenEditors;
    private bool IsOpenEditor(EditorTab editor) => editorTabViewHost.Contains(editor);

    private async void TabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.Source != Tabs)
        {
            return;
        }

        viewModel.EditorTabs.SelectTab(ActiveEditor?.ViewModel);
        if (Schema == null)
        {
            return;
        }

        foreach (var item in e.RemovedItems)
        {
            if (item is TabItem { Tag: EditorTab previousEditor })
            {
                previousEditor.InvalidateCompletion();
            }
        }

        UpdateConnectionControls();
        await RefreshExplorerAsync();
    }

    private EditorTab AddTab(string sql = "", Profile? restoredProfile = null, bool inheritConnection = true)
    {
        EditorTabViewModel tab = viewModel.EditorTabs.AddTab(sql, restoredProfile, inheritConnection);
        return editorTabViewHost.Get(tab);
    }

    private EditorTabViewModel CreateEditorTab(string sql, Profile? restoredProfile, bool inheritConnection) =>
        editorTabFactory.Create(sql, restoredProfile, inheritConnection);

    private void EditorTabsChanged(object? sender, NotifyCollectionChangedEventArgs e) => editorTabViewHost.Synchronize(e);

    private void ViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(EditorTabsViewModel.SelectedTab))
        {
            return;
        }

        editorTabViewHost.Select(viewModel.EditorTabs.SelectedTab);
    }

}
