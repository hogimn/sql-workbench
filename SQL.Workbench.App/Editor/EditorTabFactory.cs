using System.Windows.Controls;
using SqlWorkbench.Help;

namespace SqlWorkbench.Editor;

internal sealed class EditorTabFactory(
    WorkspaceSession workspace,
    EditorTabViewHost editorTabs,
    EditorTabsViewModel editorTabsViewModel,
    EditorTabCloseCoordinator editorTabCloseCoordinator,
    EditorTabActionFactory actionFactory,
    EditorZoomCoordinator editorZoom,
    SqlCompletionCoordinator completion,
    WorkbenchShortcuts shortcuts,
    VimRegisterStore registerStore)
{
    public EditorTabViewModel Create(string sql, Profile? restoredProfile, bool inheritConnection)
    {
        EditorTab? previous = inheritConnection && restoredProfile == null ? editorTabs.SelectedEditor : null;
        TabConnection? inheritedConnection = previous?.Database.Current;
        Profile? connectionProfile = restoredProfile ?? inheritedConnection?.Profile;
        var database = new TabConnectionState(connectionProfile, inheritedConnection)
        {
            Schemas = previous?.Database.Schemas,
            SelectedSchema = previous?.Database.SelectedSchema
        };
        var editor = new EditorTab(sql,
            editorTabs.UniqueTabTitle(connectionProfile?.Name ?? "SQL"),
            workspace.EditorFontSize,
            database,
            registerStore);
        editor.Vim.SetEnabled(workspace.VimModeEnabled);
        editor.SetViewModel(new EditorTabViewModel(actionFactory.Create(editor), database, editor.Sql.Text, editor.Name));
        editorZoom.Bind(editor);
        editor.RefreshResultShortcutLabels(shortcuts);
        editor.Sql.TextArea.TextEntered += async (_, args) =>
        {
            if (args.Text == "." && editorTabs.SelectedEditor == editor && editor.Database.Current != null)
            {
                await completion.ShowAsync(editor, automatic: true);
            }
        };
        AddTabMenu(editor);
        editor.UpdateControls();
        editorTabs.Register(editor.ViewModel!, editor);
        return editor.ViewModel!;
    }

    private void AddTabMenu(EditorTab editor)
    {
        var menu = new ContextMenu();
        menu.SetResourceReference(Control.BackgroundProperty, "WorkbenchSurface");
        menu.SetResourceReference(Control.ForegroundProperty, "WorkbenchText");
        var rename = new MenuItem { Header = "Rename tab" };
        var close = new MenuItem { Header = "Close tab", InputGestureText = "Ctrl+W" };
        var closeOthers = new MenuItem { Header = "Close other tabs" };
        var closeAll = new MenuItem { Header = "Close all tabs" };
        rename.Command = editorTabsViewModel.RenameTabCommand;
        close.Command = editorTabsViewModel.CloseEditorTabCommand;
        closeOthers.Command = editorTabsViewModel.CloseOtherTabsCommand;
        closeAll.Command = editorTabsViewModel.CloseAllTabsCommand;
        rename.CommandParameter = close.CommandParameter = closeOthers.CommandParameter = editor.ViewModel;
        menu.Opened += (_, _) =>
        {
            rename.InputGestureText = shortcuts.Display(ShortcutAction.Rename);
            rename.IsEnabled = !editorTabCloseCoordinator.IsClosing;
            close.IsEnabled = !editorTabCloseCoordinator.IsClosing;
            closeOthers.IsEnabled = !editorTabCloseCoordinator.IsClosing && editorTabsViewModel.Tabs.Count > 1;
            closeAll.IsEnabled = !editorTabCloseCoordinator.IsClosing;
        };

        menu.Items.Add(rename);
        menu.Items.Add(new Separator());
        menu.Items.Add(close);
        menu.Items.Add(closeOthers);
        menu.Items.Add(closeAll);
        editor.HeaderLabel.ContextMenu = menu;
    }
}
