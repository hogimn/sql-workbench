using System.Text.Json.Serialization;

namespace SqlWorkbench.Workspace;

public sealed record ScriptDocument(string Text, string? Path, DateTime? Stamp, bool Modified, string? Title = null,
        Profile? ConnectionProfile = null);
public sealed record WorkspaceState(Profile? Profile, string[]? Scripts = null,
        ScriptDocument[]? Documents = null, Profile[]? Profiles = null, bool? DarkMode = null,
        [property: JsonPropertyName("DefaultTnsDirectory")] string? DefaultAliasDirectory = null,
        SqlFavorite[]? Favorites = null, double EditorFontSize = WorkspaceState.DefaultEditorFontSize,
        bool VimModeEnabled = false)
{
    public const double DefaultEditorFontSize = 15;
    public const double DefaultGridFontSize = 13;

    public double GridFontSize { get; init; } = DefaultGridFontSize;
    public Dictionary<string, string>? ShortcutOverrides { get; init; }

    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; init; }
}
