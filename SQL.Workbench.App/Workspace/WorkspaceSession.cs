namespace SqlWorkbench.Workspace;

internal sealed class WorkspaceSession
{
    private WorkspaceState state = new(null, Profiles: [], Favorites: []);

    public Profile? LastProfile => state.Profile;
    public IReadOnlyList<Profile> Profiles => state.Profiles ?? [];
    public string? DefaultAliasDirectory => state.DefaultAliasDirectory;
    public bool? PreferredDarkMode => state.DarkMode;
    public IReadOnlyList<SqlFavorite> Favorites => state.Favorites ?? [];
    public double EditorFontSize => state.EditorFontSize;
    public double GridFontSize => state.GridFontSize;
    public IReadOnlyDictionary<string, string>? ShortcutOverrides => state.ShortcutOverrides;
    public bool VimModeEnabled => state.VimModeEnabled;

    public void Restore(WorkspaceState savedState) => state = savedState;

    public bool UpdateConnections(IReadOnlyList<Profile> profiles, string? defaultAliasDirectory)
    {
        bool profilesChanged = !Profiles.SequenceEqual(profiles);
        bool aliasDirectoryChanged = DefaultAliasDirectory != defaultAliasDirectory;
        if (!profilesChanged && !aliasDirectoryChanged)
        {
            return false;
        }

        state = state with
        {
            Profiles = [.. profiles],
            DefaultAliasDirectory = defaultAliasDirectory
        };
        return true;
    }

    public void RememberConnection(Profile profile) => state = state with { Profile = profile };

    public void ReplaceFavorites(IReadOnlyList<SqlFavorite> favorites) =>
        state = state with { Favorites = [.. favorites] };

    public void SetPreferredDarkMode(bool isDark) => state = state with { DarkMode = isDark };

    public void SetVimModeEnabled(bool enabled) => state = state with { VimModeEnabled = enabled };

    public void SetEditorFontSize(double fontSize) =>
        state = state with { EditorFontSize = Math.Clamp(fontSize, 10, 36) };

    public void SetGridFontSize(double fontSize) =>
        state = state with { GridFontSize = Math.Clamp(fontSize, 10, 36) };

    public void SetShortcutOverrides(Dictionary<string, string> overrides) =>
        state = state with { ShortcutOverrides = overrides.Count == 0 ? null : new(overrides) };

    public WorkspaceState Capture(IReadOnlyList<ScriptDocument> documents) => state with
    {
        Documents = [.. documents],
        Scripts = null
    };
}
