using System.IO;
using SqlWorkbench.Workspace;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed class WorkspaceCoordinatorTests
{
    [Fact]
    public void SaveWritesTheCurrentWorkspace()
    {
        using var directory = new TemporaryDirectory();
        string path = Path.Combine(directory.Path, "workspace.json");
        var interaction = new FakeConflictInteraction();
        var coordinator = new WorkspaceCoordinator(new WorkspaceStore(path), interaction);
        coordinator.Load();
        var profile = CreateProfile("Saved");
        WorkspaceState state = new(profile, Profiles: [profile]);

        WorkspaceSaveResult result = coordinator.Save(state, closingWindow: false);

        Assert.Equal(WorkspaceSaveOutcome.Saved, result.Outcome);
        Assert.True(result.MayContinue);
        Assert.Equal(profile, new WorkspaceStore(path).Load().Profile);
        Assert.Equal(0, interaction.ChooseFileCalls);
    }

    [Fact]
    public void SaveConflictCreatesARecoveryCopyWithoutOverwritingTheOtherWindow()
    {
        using var directory = new TemporaryDirectory();
        string workspacePath = Path.Combine(directory.Path, "workspace.json");
        string recoveryPath = Path.Combine(directory.Path, "recovery.json");
        var store = new WorkspaceStore(workspacePath);
        store.Save(new WorkspaceState(CreateProfile("First")));
        var coordinator = new WorkspaceCoordinator(store, new FakeConflictInteraction { RecoveryPath = recoveryPath });
        coordinator.Load();
        var otherWindow = new WorkspaceStore(workspacePath);
        otherWindow.Save(otherWindow.Load() with { Profile = CreateProfile("Second") });
        WorkspaceState unsavedState = new(CreateProfile("First"), Documents: [new ScriptDocument("SELECT 1", null, null, false)]);

        WorkspaceSaveResult result = coordinator.Save(unsavedState, closingWindow: false);

        Assert.Equal(WorkspaceSaveOutcome.RecoveryCopySaved, result.Outcome);
        Assert.True(result.MayContinue);
        Assert.Equal("Second", new WorkspaceStore(workspacePath).Load().Profile?.Name);
        Assert.Equal("SELECT 1", Assert.Single(new WorkspaceStore(recoveryPath).Load().Documents!).Text);
    }

    [Fact]
    public void ClosingAfterConflictCanCloseWithoutSaving()
    {
        using var directory = new TemporaryDirectory();
        var (coordinator, workspacePath, otherWindow) = CreateConflictedWorkspace(directory.Path,
            new FakeConflictInteraction { Action = WorkspaceConflictAction.CloseWithoutSaving });
        otherWindow.Save(otherWindow.Load() with { Profile = CreateProfile("Other window") });

        WorkspaceSaveResult result = coordinator.Save(new WorkspaceState(CreateProfile("This window")), closingWindow: true);

        Assert.Equal(WorkspaceSaveOutcome.ClosedWithoutSaving, result.Outcome);
        Assert.True(result.MayContinue);
        Assert.Equal("Other window", new WorkspaceStore(workspacePath).Load().Profile?.Name);
    }

    [Fact]
    public void CancellingRecoveryKeepsTheWindowOpen()
    {
        using var directory = new TemporaryDirectory();
        var (coordinator, _, otherWindow) = CreateConflictedWorkspace(directory.Path,
            new FakeConflictInteraction { Action = WorkspaceConflictAction.Cancel });
        otherWindow.Save(otherWindow.Load() with { Profile = CreateProfile("Other window") });

        WorkspaceSaveResult result = coordinator.Save(new WorkspaceState(CreateProfile("This window")), closingWindow: true);

        Assert.Equal(WorkspaceSaveOutcome.Cancelled, result.Outcome);
        Assert.False(result.MayContinue);
        Assert.NotNull(result.Message);
    }

    [Fact]
    public void InvalidWorkspaceCannotBeOverwrittenAfterRestoreFails()
    {
        using var directory = new TemporaryDirectory();
        string workspacePath = Path.Combine(directory.Path, "workspace.json");
        const string invalidJson = "{ invalid";
        File.WriteAllText(workspacePath, invalidJson);
        var coordinator = new WorkspaceCoordinator(new WorkspaceStore(workspacePath), new FakeConflictInteraction());

        Assert.Throws<System.Text.Json.JsonException>(coordinator.Load);
        WorkspaceSaveResult result = coordinator.Save(new WorkspaceState(CreateProfile("Should not replace")), closingWindow: false);

        Assert.Equal(WorkspaceSaveOutcome.Cancelled, result.Outcome);
        Assert.Equal(invalidJson, File.ReadAllText(workspacePath));
    }

    private static (WorkspaceCoordinator Coordinator, string WorkspacePath, WorkspaceStore OtherWindow)
        CreateConflictedWorkspace(string directoryPath, FakeConflictInteraction interaction)
    {
        string workspacePath = Path.Combine(directoryPath, "workspace.json");
        var store = new WorkspaceStore(workspacePath);
        store.Save(new WorkspaceState(CreateProfile("First")));
        var coordinator = new WorkspaceCoordinator(store, interaction);
        coordinator.Load();
        return (coordinator, workspacePath, new WorkspaceStore(workspacePath));
    }

    private static Profile CreateProfile(string name) =>
        new(name, "localhost", "1521", "FREEPDB1", "demo");

    private sealed class FakeConflictInteraction : IWorkspaceConflictInteraction
    {
        public WorkspaceConflictAction Action { get; init; } = WorkspaceConflictAction.SaveRecoveryCopy;
        public string? RecoveryPath { get; init; }
        public int ChooseFileCalls { get; private set; }

        public WorkspaceConflictAction ChooseConflictAction() => Action;

        public string? ChooseRecoveryFile()
        {
            ChooseFileCalls++;
            return RecoveryPath;
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        public TemporaryDirectory() => Directory.CreateDirectory(Path);

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
