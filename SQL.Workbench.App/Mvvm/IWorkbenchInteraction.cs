using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Win32;

namespace SqlWorkbench.Mvvm;

internal interface IWorkbenchInteraction
{
    bool Confirm(string message, string title, MessageBoxButton buttons, MessageBoxImage image);
    void CopyText(string text);
    string? ChooseFile(string title, string filter, string? fileName = null);
    IReadOnlyList<string> ChooseFiles(string title, string filter);
    string? ChooseSaveFile(string title, string filter, string defaultExtension, string fileName);
}

internal sealed class WpfWorkbenchInteraction(Window owner) : IWorkbenchInteraction
{
    public bool Confirm(string message, string title, MessageBoxButton buttons, MessageBoxImage image) =>
        MessageBox.Show(owner, message, title, buttons, image) is MessageBoxResult.OK or MessageBoxResult.Yes;

    public void CopyText(string text) => Clipboard.SetText(text);

    public string? ChooseFile(string title, string filter, string? fileName = null)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = filter, FileName = fileName ?? "" };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    public IReadOnlyList<string> ChooseFiles(string title, string filter)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = filter,
            Multiselect = true,
            CheckFileExists = true
        };
        return dialog.ShowDialog(owner) == true ? dialog.FileNames : [];
    }

    public string? ChooseSaveFile(string title, string filter, string defaultExtension, string fileName)
    {
        var dialog = new SaveFileDialog
        {
            Title = title,
            Filter = filter,
            DefaultExt = defaultExtension,
            AddExtension = true,
            FileName = fileName
        };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    public static bool TryCopyText(string text)
    {
        try
        {
            Clipboard.SetText(text);
            return true;
        }
        catch (ExternalException)
        {
            return false;
        }
    }

    public static string? TryReadClipboardText()
    {
        try
        {
            return Clipboard.GetText();
        }
        catch (ExternalException)
        {
            return null;
        }
    }
}
