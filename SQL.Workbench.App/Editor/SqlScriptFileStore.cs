using System.IO;
using System.Text;

namespace SqlWorkbench.Editor;

internal static class SqlScriptFileStore
{
    public static OpenedScriptFile Read(string path) =>
        new(File.ReadAllText(path), File.GetLastWriteTimeUtc(path));

    public static bool HasChangedOnDisk(string path, DateTime? savedTime) =>
        savedTime == null || !File.Exists(path) || File.GetLastWriteTimeUtc(path) != savedTime;

    public static DateTime Write(string path, string sql)
    {
        string directory = Path.GetDirectoryName(path) ?? ".";
        string temporaryPath = Path.Combine(directory, $".sql-workbench-{Guid.NewGuid():N}.tmp");

        try
        {
            File.WriteAllText(temporaryPath, sql, new UTF8Encoding(false));
            File.Move(temporaryPath, path, true);
            return File.GetLastWriteTimeUtc(path);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }
}

internal sealed record OpenedScriptFile(string Text, DateTime LastWriteTimeUtc);
