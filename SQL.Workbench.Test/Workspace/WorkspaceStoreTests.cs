using SqlWorkbench.Workspace;
using Xunit;

namespace SqlWorkbench.WorkspaceTests;

public sealed class WorkspaceStoreTests
{
    [Fact]
    public void WorkspacePreservesProviderSettingsAndDefaultsLegacyProfiles()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, """
                {"Profiles":[
                    {"Name":"Legacy","Host":"localhost","Port":"1521","Service":"FREEPDB1","Username":"demo"},
                    {"Name":"Old SQL Server","Host":"localhost","Port":"14339","Service":"master","Username":"sa","Provider":1,"TrustServerCertificate":true}
                ]}
                """);
            var store = new WorkspaceStore(path);
            var state = store.Load();
            var oracle = state.Profiles![0];
            Assert.Equal(Profile.DefaultProviderName, oracle.Provider);
            var sqlServer = state.Profiles[1];
            Assert.Equal("SQL Server", sqlServer.Provider);
            Assert.True(sqlServer.TrustServerCertificate);
            var custom = new Profile("Custom", "localhost", "5432", "example", "demo", Provider: "Custom database",
                ConnectionOptions: new Dictionary<string, string> { ["mode"] = "preferred" });
            store.Save(state with { Profiles = [oracle, sqlServer, custom] });
            var saved = store.Load().Profiles!;
            Assert.Equal(sqlServer, saved[1]);
            Assert.Equal(custom.Provider, saved[2].Provider);
            Assert.Equal("preferred", saved[2].ConnectionOptions?["mode"]);
            Assert.True(custom.HasSameCredentialsTarget(saved[2]));
            Assert.True(custom.HasSameNameAndCredentialsTarget(saved[2]));
            Assert.False(custom.HasSameNameAndCredentialsTarget(saved[2] with { Name = "Different" }));
            Assert.False(custom.HasSameCredentialsTarget(saved[2] with { ConnectionOptions = null }));
            Assert.False(oracle.HasSameCredentialsTarget(oracle with { Provider = "SQL Server" }));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("{}", null)]
    [InlineData("{\"DarkMode\":false}", false)]
    [InlineData("{\"DarkMode\":true}", true)]
    public void WorkspaceRoundTripsThemePreference(string json, bool? expected)
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, json);
            var store = new WorkspaceStore(path);
            var state = store.Load();
            Assert.Equal(expected, state.DarkMode);

            store.Save(state);
            Assert.Equal(expected, new WorkspaceStore(path).Load().DarkMode);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void WorkspacePreservesConflictingSnapshotsAndRestoresLegacyFiles()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"SqlWorkbench.Checks.{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "workspace.json");
            var first = new WorkspaceStore(path);
            var second = new WorkspaceStore(path);
            File.WriteAllText(path, """
                {"Scripts":["select 1 from dual"],"EditorFontSize":99}
                """);
            var legacy = first.Load();
            Assert.True(legacy.Documents is [{ Text: "select 1 from dual", Modified: false }] &&
                legacy.EditorFontSize == 36, "Legacy scripts and font settings are restored.");
            Assert.True(second.Load().Documents is [{ Text: "select 1 from dual" }]);

            var profile = new Profile("Demo", "localhost", "1521", "FREEPDB1", "demo", "protected", AliasDirectory: "tns");
            var document = new ScriptDocument("select 2 from dual", null, null, true, "Draft");
            var snapshot = new WorkspaceState(profile, Documents: [document], Profiles: [profile]);
            first.Save(snapshot);
            using var versioned = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
            Assert.Equal(1, versioned.RootElement.GetProperty("schemaVersion").GetInt32());
            Assert.Throws<WorkspaceConflictException>(() => second.Save(new WorkspaceState(null)));
            var persisted = new WorkspaceStore(path).Load();
            Assert.True(persisted.Documents is [var restored] && restored == document, "Draft SQL and tab title round-trip.");
            Assert.True(persisted.Profile?.ProtectedPassword == null &&
                persisted.Profiles is [{ ProtectedPassword: "protected" }] &&
                persisted.DefaultAliasDirectory == "tns", "Saved profiles and alias settings survive without duplicating the last password.");

            string recovery = Path.Combine(directory, "recover.json");
            second.SaveRecovery(recovery, new WorkspaceState(null));
            Assert.True(new WorkspaceStore(recovery).Load().Documents is [], "Recovery preserves the other writer's work.");
            Assert.True(second.Load().Documents is [var latest] && latest == document, "Reload captures the latest version.");
            second.Save(new WorkspaceState(null));
            Assert.Throws<WorkspaceConflictException>(() => first.Save(snapshot));
            second.PreventOverwrite();
            Assert.Throws<WorkspaceConflictException>(() => second.Save(snapshot));
            Assert.True(new WorkspaceStore(path).Load().Documents is [], "A workspace marked unsafe remains intact.");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("{\"schemaVersion\":2,\"Documents\":[]}")]
    [InlineData("{\"schemaVersion\":null}")]
    [InlineData("{\"Documents\":[")]
    [InlineData("null")]
    public void UnsupportedOrDamagedWorkspaceCannotBeOverwritten(string original)
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, original);
            var store = new WorkspaceStore(path);
            Assert.Throws<System.Text.Json.JsonException>(() => store.Load());
            Assert.Throws<WorkspaceConflictException>(() => store.Save(new WorkspaceState(null)));
            Assert.Equal(original, File.ReadAllText(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
