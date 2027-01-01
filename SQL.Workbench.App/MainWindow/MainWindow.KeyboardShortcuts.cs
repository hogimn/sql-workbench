using System.Windows;
using System.Windows.Input;
using SqlWorkbench.Help;

namespace SqlWorkbench;

public partial class MainWindow
{
    private readonly WorkbenchShortcuts shortcuts = new();

    private async void WindowKeyDown(object sender, KeyEventArgs e) =>
        await editorKeyboardCoordinator.HandlePreviewKeyAsync(e, ActiveEditor, Keyboard.Modifiers);

    private void OpenKeyboardShortcuts(object sender, RoutedEventArgs e)
    {
        var draft = new WorkbenchShortcuts();
        draft.Load(shortcuts.Save());
        if (new KeyboardShortcutsWindow(draft) { Owner = this }.ShowDialog() == true)
        {
            var overrides = draft.Save();
            shortcuts.Load(overrides);
            WorkspaceSession.SetShortcutOverrides(overrides);
            RefreshShortcutLabels();
            SaveWorkspace();
        }
    }

    private void RefreshShortcutLabels()
    {
        openSqlButton.ToolTip = $"Open SQL ({shortcuts.Display(ShortcutAction.Open)})";
        saveSqlButton.ToolTip = $"Save SQL ({shortcuts.Display(ShortcutAction.Save)})";
        ObjectFilter.ToolTip = $"Find table or view ({shortcuts.Display(ShortcutAction.FindExplorerObject)}).";
        foreach (var editor in OpenEditorTabs)
        {
            editor.RefreshResultShortcutLabels(shortcuts);
        }
    }
}
