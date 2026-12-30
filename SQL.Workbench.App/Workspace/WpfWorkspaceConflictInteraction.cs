using System.Windows;
using Microsoft.Win32;

namespace SqlWorkbench.Workspace;

internal sealed class WpfWorkspaceConflictInteraction(Window owner) : IWorkspaceConflictInteraction
{
    public WorkspaceConflictAction ChooseConflictAction()
    {
        MessageBoxResult choice = MessageBox.Show(owner,
            "Save a recovery copy before closing? Choose No to close without saving this window's workspace changes.",
            "Workspace recovery", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);

        return choice switch
        {
            MessageBoxResult.Yes => WorkspaceConflictAction.SaveRecoveryCopy,
            MessageBoxResult.No => WorkspaceConflictAction.CloseWithoutSaving,
            _ => WorkspaceConflictAction.Cancel
        };
    }

    public string? ChooseRecoveryFile()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Save a workspace recovery copy",
            Filter = "Workspace file (*.json)|*.json",
            FileName = "workspace-recovery.json",
            AddExtension = true
        };

        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }
}
