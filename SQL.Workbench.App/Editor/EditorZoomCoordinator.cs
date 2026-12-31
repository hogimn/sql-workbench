using System.Windows;
using System.Windows.Input;

namespace SqlWorkbench.Editor;

internal sealed class EditorZoomCoordinator(WorkspaceSession workspace, EditorTabViewHost editorTabs)
{
    public void Bind(EditorTab editor)
    {
        BindZoomKeys(editor.Sql, Adjust);
        editor.Results.BindGridZoom(AdjustGrid);
        editor.Results.SetGridFontSize(workspace.GridFontSize);
        editor.Sql.PreviewMouseWheel += (_, args) =>
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                args.Handled = true;
                Adjust(Math.Sign(args.Delta));
            }
        };
    }

    internal static void BindZoomKeys(UIElement target, Action<int> adjust)
    {
        target.InputBindings.Add(new KeyBinding(NavigationCommands.IncreaseZoom, Key.OemPlus, ModifierKeys.Control));
        target.InputBindings.Add(new KeyBinding(NavigationCommands.IncreaseZoom, Key.OemPlus,
            ModifierKeys.Control | ModifierKeys.Shift));
        target.InputBindings.Add(new KeyBinding(NavigationCommands.IncreaseZoom, Key.Add, ModifierKeys.Control));
        target.InputBindings.Add(new KeyBinding(NavigationCommands.DecreaseZoom, Key.OemMinus, ModifierKeys.Control));
        target.InputBindings.Add(new KeyBinding(NavigationCommands.DecreaseZoom, Key.Subtract, ModifierKeys.Control));
        target.CommandBindings.Add(new CommandBinding(NavigationCommands.IncreaseZoom, (_, _) => adjust(1)));
        target.CommandBindings.Add(new CommandBinding(NavigationCommands.DecreaseZoom, (_, _) => adjust(-1)));
    }

    public void Adjust(int change)
    {
        workspace.SetEditorFontSize(workspace.EditorFontSize + change);
        foreach (EditorTab editor in editorTabs.OpenEditors)
        {
            editor.Sql.FontSize = workspace.EditorFontSize;
        }
    }

    private void AdjustGrid(int change)
    {
        workspace.SetGridFontSize(workspace.GridFontSize + change);
        foreach (EditorTab editor in editorTabs.OpenEditors)
        {
            editor.Results.SetGridFontSize(workspace.GridFontSize);
        }
    }
}
