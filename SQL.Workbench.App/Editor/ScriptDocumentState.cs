namespace SqlWorkbench.Editor;

internal sealed class ScriptDocumentState(string initialSql, string defaultTitle)
{
    private string? savedText = initialSql;
    private string defaultTitle = defaultTitle;

    public string? Path { get; private set; }
    public DateTime? LastWriteTime { get; private set; }
    public string? CustomTitle { get; private set; }
    public string Title => CustomTitle ?? (Path == null ? defaultTitle : System.IO.Path.GetFileName(Path));

    public bool HasUnsavedChanges(string currentSql) => currentSql != savedText;

    public void SetFile(string? path, DateTime? lastWriteTime, string? savedSql)
    {
        Path = path;
        LastWriteTime = lastWriteTime;
        savedText = savedSql;
    }

    public void SetDefaultTitle(string title) => defaultTitle = title;

    public void SetCustomTitle(string? title) => CustomTitle = string.IsNullOrWhiteSpace(title) ? null : title;
}
