using System.Windows.Input;

namespace SqlWorkbench;

public partial class MainWindow
{
    private async void WindowKeyDown(object sender, KeyEventArgs e) =>
        await editorKeyboardCoordinator.HandlePreviewKeyAsync(e, ActiveEditor, Keyboard.Modifiers);
}
