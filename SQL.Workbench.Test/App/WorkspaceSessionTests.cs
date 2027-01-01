using SqlWorkbench.Workspace;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed class WorkspaceSessionTests
{
    [Fact]
    public void NewSessionUsesWorkspaceDefaults()
    {
        var session = new WorkspaceSession();

        Assert.Null(session.LastProfile);
        Assert.Empty(session.Profiles);
        Assert.Null(session.DefaultAliasDirectory);
        Assert.Null(session.PreferredDarkMode);
        Assert.Empty(session.Favorites);
        Assert.Equal(WorkspaceState.DefaultEditorFontSize, session.EditorFontSize);
    }

    [Fact]
    public void RestoreAndCaptureKeepWorkspaceSettingsAndReplaceDocuments()
    {
        var profile = CreateProfile("Saved");
        var favorite = new SqlFavorite("Report", "SELECT 1", profile);
        var session = new WorkspaceSession();
        session.Restore(new WorkspaceState(profile, Scripts: ["legacy SQL"], Profiles: [profile],
            DarkMode: true, DefaultAliasDirectory: "alias-folder", Favorites: [favorite], EditorFontSize: 18));
        session.SetShortcutOverrides(new Dictionary<string, string> { ["Export"] = "F8" });
        var document = new ScriptDocument("SELECT 2", "report.sql", null, false, ConnectionProfile: profile);

        WorkspaceState captured = session.Capture([document]);

        Assert.Same(profile, captured.Profile);
        Assert.Equal([profile], captured.Profiles ?? []);
        Assert.Equal("alias-folder", captured.DefaultAliasDirectory);
        Assert.True(captured.DarkMode);
        Assert.Equal([favorite], captured.Favorites ?? []);
        Assert.Equal(18, captured.EditorFontSize);
        Assert.Equal("F8", captured.ShortcutOverrides?["Export"]);
        Assert.Null(captured.Scripts);
        Assert.Equal([document], captured.Documents ?? []);
    }

    [Fact]
    public void UpdateConnectionsReportsWhetherSavedConnectionsChanged()
    {
        var session = new WorkspaceSession();
        Profile[] profiles = [CreateProfile("First"), CreateProfile("Second")];

        Assert.True(session.UpdateConnections(profiles, "aliases"));
        Assert.False(session.UpdateConnections(profiles, "aliases"));
        Assert.True(session.UpdateConnections([profiles[0]], "aliases"));
        Assert.True(session.UpdateConnections([profiles[0]], "new-aliases"));

        Assert.Equal([profiles[0]], session.Profiles);
        Assert.Equal("new-aliases", session.DefaultAliasDirectory);
    }

    [Fact]
    public void UpdateMethodsKeepCurrentConnectionAndClampEditorFontSize()
    {
        var session = new WorkspaceSession();
        var profile = CreateProfile("Saved");
        var favorite = new SqlFavorite("Report", "SELECT 1", profile);

        session.RememberConnection(profile);
        session.ReplaceFavorites([favorite]);
        session.SetPreferredDarkMode(isDark: true);
        session.SetEditorFontSize(50);

        Assert.Same(profile, session.LastProfile);
        Assert.Equal([favorite], session.Favorites);
        Assert.True(session.PreferredDarkMode);
        Assert.Equal(36, session.EditorFontSize);

        session.SetEditorFontSize(0);

        Assert.Equal(10, session.EditorFontSize);
    }

    private static Profile CreateProfile(string name) =>
        new(name, "localhost", "1521", "FREEPDB1", "demo");
}
