using System.Text.Json;

namespace SqlWorkbench.Workspace;

public sealed class WorkspaceConflictException() : IOException(
    "Another instance saved this workspace. The current window's changes are still open.");

public sealed class WorkspaceStore(string path)
{
    private const int CurrentSchemaVersion = 1;
    private string? loadedSnapshot;
    private bool canOverwrite = true;

    public WorkspaceState Load()
    {
        loadedSnapshot = AtomicFile.ReadText(path);
        try
        {
            var state = loadedSnapshot == null ? new WorkspaceState(null) :
                JsonSerializer.Deserialize<WorkspaceState>(loadedSnapshot)
                ?? throw new JsonException("The workspace must contain a JSON object.");
            return Normalize(Migrate(state));
        }
        catch (JsonException)
        {
            PreventOverwrite();
            throw;
        }
    }

    private static WorkspaceState Migrate(WorkspaceState state) => state.SchemaVersion switch
    {
        0 => MigrateUnversionedWorkspace(state),
        CurrentSchemaVersion => state,
        _ => throw new JsonException($"Unsupported workspace schema version {state.SchemaVersion}.")
    };

    private static WorkspaceState MigrateUnversionedWorkspace(WorkspaceState state)
    {
        var previousProfile = state.Profile;
        var profiles = state.Profiles ?? (previousProfile == null ? [] : [previousProfile]);
        var documents = state.Documents ??
            state.Scripts?.Select(sql => new ScriptDocument(sql, null, null, false)).ToArray() ?? [];
        var defaultAliasDirectory = state.DefaultAliasDirectory ?? previousProfile?.AliasDirectory ??
            profiles.LastOrDefault(profile => !string.IsNullOrWhiteSpace(profile.AliasDirectory))?.AliasDirectory;

        return state with
        {
            Documents = documents,
            Profiles = profiles,
            DefaultAliasDirectory = defaultAliasDirectory,
            Scripts = null,
            SchemaVersion = CurrentSchemaVersion
        };
    }

    private static WorkspaceState Normalize(WorkspaceState state) => state with
    {
        Documents = state.Documents ?? [],
        Profiles = state.Profiles ?? [],
        Favorites = state.Favorites ?? [],
        EditorFontSize = Math.Clamp(state.EditorFontSize, 10, 36),
        GridFontSize = Math.Clamp(state.GridFontSize, 10, 36)
    };

    public void Save(WorkspaceState state)
    {
        string snapshot = Serialize(state);
        AtomicFile.WithWriterLock("SqlWorkbench.Workspace", () =>
        {
            if (!canOverwrite || AtomicFile.ReadText(path) != loadedSnapshot)
            {
                throw new WorkspaceConflictException();
            }
            AtomicFile.WriteText(path, snapshot);
            loadedSnapshot = snapshot;
        });
    }

    public void PreventOverwrite() => canOverwrite = false;

    public void SaveRecovery(string destination, WorkspaceState state)
    {
        if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
        {
            throw new IOException("Choose a different file for the workspace recovery copy.");
        }
        AtomicFile.WriteText(destination, Serialize(state));
    }

    private static string Serialize(WorkspaceState state)
    {
        state = Normalize(Migrate(state));
        return JsonSerializer.Serialize(state with
        {
            Profile = state.Profile == null ? null : state.Profile with { ProtectedPassword = null }
        });
    }
}
