using System.Windows;
using SqlWorkbench.Queries;
using SqlWorkbench.ViewModels;

namespace SqlWorkbench.Editor;

internal sealed class WpfEditorTabCloseInteraction(
    Window owner,
    MainWindowViewModel viewModel,
    Action<EditorTab> selectEditor) : IEditorTabCloseInteraction
{
    public async Task<bool> CanCloseAsync(EditorTab editor)
    {
        MessageBoxResult save = editor.IsModified
            ? MessageBox.Show(owner, $"Save changes in {editor.Name} before closing?", "Unsaved SQL",
                MessageBoxButton.YesNoCancel, MessageBoxImage.Question)
            : MessageBoxResult.No;
        if (save == MessageBoxResult.Cancel)
        {
            return false;
        }

        bool rollback = editor.Session?.HasChanges == true;
        if (rollback && MessageBox.Show(owner, $"Roll back pending changes in {editor.Name}?", "Pending transaction",
            MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK)
        {
            return false;
        }
        if (save == MessageBoxResult.Yes &&
            (editor.ViewModel is not { } tab || !viewModel.EditorTabs.SaveScriptForTab(tab)))
        {
            return false;
        }

        return !rollback || await EditorTransactionCommands.FinishAsync(editor, commit: false);
    }

    public void Select(EditorTab editor) => selectEditor(editor);

    public void ShowStatus(string message) => viewModel.Status = message;
}
