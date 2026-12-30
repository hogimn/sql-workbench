using System.Windows.Controls;
using System.Windows.Input;

namespace SqlWorkbench.Editor;

internal sealed class EditorZoomCoordinator(WorkspaceSession workspace, EditorTabViewHost editorTabs)
{
    public void Bind(EditorTab editor)
    {
        editor.Sql.InputBindings.Add(new KeyBinding(NavigationCommands.IncreaseZoom, Key.OemPlus, ModifierKeys.Control));
        editor.Sql.InputBindings.Add(new KeyBinding(NavigationCommands.IncreaseZoom, Key.OemPlus,
            ModifierKeys.Control | ModifierKeys.Shift));
        editor.Sql.InputBindings.Add(new KeyBinding(NavigationCommands.IncreaseZoom, Key.Add, ModifierKeys.Control));
        editor.Sql.InputBindings.Add(new KeyBinding(NavigationCommands.DecreaseZoom, Key.OemMinus, ModifierKeys.Control));
        editor.Sql.InputBindings.Add(new KeyBinding(NavigationCommands.DecreaseZoom, Key.Subtract, ModifierKeys.Control));
        editor.Sql.CommandBindings.Add(new CommandBinding(NavigationCommands.IncreaseZoom, (_, _) => Adjust(1)));
        editor.Sql.CommandBindings.Add(new CommandBinding(NavigationCommands.DecreaseZoom, (_, _) => Adjust(-1)));
        editor.Sql.PreviewMouseWheel += (_, args) =>
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                args.Handled = true;
                Adjust(Math.Sign(args.Delta));
            }
        };
    }

    public void Adjust(int change)
    {
        workspace.SetEditorFontSize(workspace.EditorFontSize + change);
        foreach (EditorTab editor in editorTabs.OpenEditors)
        {
            editor.Sql.FontSize = workspace.EditorFontSize;
        }
    }
}
