using System.Windows.Input;

namespace SqlWorkbench;

public partial class MainWindow
{
    private async void WindowKeyDown(object sender, KeyEventArgs e)
    {
        var editor = ActiveEditor;
        if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.Control &&
            editor is { IsRenaming: false } && editor.Sql.IsKeyboardFocusWithin)
        {
            e.Handled = true;
            await completionCoordinator.ShowAsync(editor);
            return;
        }

        e.Handled = await editorKeyboardCoordinator.HandleAsync(new EditorKeyboardInput(
            e.Key,
            e.SystemKey,
            Keyboard.Modifiers,
            editor,
            editor?.Sql.IsKeyboardFocusWithin == true));
    }
}
