using System.IO;
using System.Windows;

namespace SqlWorkbench.Editor;

internal sealed class ScriptDocumentService(IWorkbenchInteraction interaction)
{
    private const string SqlFileFilter = "SQL scripts (*.sql)|*.sql|All files (*.*)|*.*";

    public IReadOnlyList<string> ChooseScriptsToOpen() =>
        interaction.ChooseFiles("Open SQL scripts", SqlFileFilter);

    public ScriptSaveResult Save(
        EditorTabViewModel document,
        IEnumerable<EditorTabViewModel> openDocuments,
        bool saveAs)
    {
        string? path = saveAs ? null : document.FilePath;
        path ??= interaction.ChooseSaveFile(
            "Save SQL script",
            SqlFileFilter,
            ".sql",
            document.FilePath == null ? "query.sql" : Path.GetFileName(document.FilePath));

        if (path == null)
        {
            return ScriptSaveResult.Cancelled;
        }

        if (openDocuments.Any(other => other != document &&
            string.Equals(other.FilePath, path, StringComparison.OrdinalIgnoreCase)))
        {
            return ScriptSaveResult.Failed("That file is already open in another tab.");
        }

        bool savingBackToSameFile = string.Equals(document.FilePath, path, StringComparison.OrdinalIgnoreCase);
        bool fileChangedOnDisk = savingBackToSameFile &&
            SqlScriptFileStore.HasChangedOnDisk(path, document.FileLastWriteTime);
        if (fileChangedOnDisk && !interaction.Confirm(
            $"The file changed outside SQL Workbench. Save over {Path.GetFileName(path)}?",
            "File changed on disk",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning))
        {
            return ScriptSaveResult.Cancelled;
        }

        try
        {
            DateTime savedTime = SqlScriptFileStore.Write(path, document.SqlText);
            document.SetScriptFile(path, savedTime, document.SqlText);
            return ScriptSaveResult.Saved;
        }
        catch (Exception error)
        {
            return ScriptSaveResult.Failed($"Could not save {Path.GetFileName(path)}. {error.Message}");
        }
    }
}

internal readonly record struct ScriptSaveResult(bool Succeeded, string? Message)
{
    public static ScriptSaveResult Saved => new(true, null);
    public static ScriptSaveResult Cancelled => new(false, null);
    public static ScriptSaveResult Failed(string message) => new(false, message);
}
