using System.Diagnostics;
using SqlWorkbench.Connections;
using SqlWorkbench.DatabaseProviders;
using SqlWorkbench.Workspace;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed class ConnectionCoordinatorTests
{
    [Fact]
    public async Task OpenConnectionsConnectsTheActiveTabAndPersistsTheProfile()
    {
        var profile = new Profile("Local", "localhost", "1521", "FREEPDB1", "demo");
        var workspace = new WorkspaceSession();
        workspace.Restore(new WorkspaceState(profile, Profiles: [profile]));
        var tab = new RecordingConnectionTab(profile);
        var view = new RecordingConnectionCoordinatorView(tab);
        var dialog = new RecordingConnectionDialogService(
            new ConnectionDialogResult([profile], null, profile, "connection string"));
        var coordinator = CreateCoordinator(workspace, view, dialog);

        await coordinator.OpenConnectionsAsync();

        Assert.Equal(profile, dialog.PreferredProfile);
        Assert.Equal("connection string", tab.Database.Current?.ConnectionString);
        Assert.Equal(profile, workspace.LastProfile);
        Assert.Equal(1, view.SaveCalls);
        Assert.Equal(1, view.UpdateCalls);
        Assert.Equal(1, view.RefreshCalls);
    }

    [Fact]
    public async Task OpenConnectionsSavesProfileChangesWhenTheDialogIsCancelled()
    {
        var original = new Profile("Local", "localhost", "1521", "FREEPDB1", "demo");
        var updated = original with { Name = "Updated local" };
        var workspace = new WorkspaceSession();
        workspace.Restore(new WorkspaceState(original, Profiles: [original]));
        var view = new RecordingConnectionCoordinatorView(new RecordingConnectionTab(original));
        var dialog = new RecordingConnectionDialogService(
            new ConnectionDialogResult([updated], "C:\\tns", null, null));
        var coordinator = CreateCoordinator(workspace, view, dialog);

        await coordinator.OpenConnectionsAsync();

        Assert.Equal(updated, Assert.Single(workspace.Profiles));
        Assert.Equal("C:\\tns", workspace.DefaultAliasDirectory);
        Assert.Equal(1, view.SaveCalls);
        Assert.Equal(1, view.UpdateCalls);
        Assert.Equal(0, view.RefreshCalls);
    }

    [Fact]
    public async Task OpenConnectionsIsBlockedWhileTabsAreClosing()
    {
        var workspace = new WorkspaceSession();
        var view = new RecordingConnectionCoordinatorView(null) { IsClosingTabs = true };
        var dialog = new RecordingConnectionDialogService(new ConnectionDialogResult([], null, null, null));
        var coordinator = CreateCoordinator(workspace, view, dialog);

        await coordinator.OpenConnectionsAsync();

        Assert.Equal(0, dialog.ShowCalls);
        Assert.Equal("Finish the query or resolve the pending transaction in this tab before changing its connection.",
            view.Status);
    }

    [Fact]
    public async Task ConnectSavedProfileConnectsTheRequestedTabWithoutOpeningTheDialog()
    {
        var profile = new Profile("Local", "localhost", "1521", "FREEPDB1", "demo", "protected password");
        var workspace = new WorkspaceSession();
        workspace.Restore(new WorkspaceState(profile, Profiles: [profile]));
        var tab = new RecordingConnectionTab(profile);
        var view = new RecordingConnectionCoordinatorView(tab);
        var dialog = new RecordingConnectionDialogService(new ConnectionDialogResult([], null, null, null));
        var coordinator = CreateCoordinator(workspace, view, dialog);

        await coordinator.ConnectSavedProfileAsync(tab, profile);

        Assert.NotNull(tab.Database.Current);
        Assert.Equal(profile, workspace.LastProfile);
        Assert.Equal(0, dialog.ShowCalls);
        Assert.Equal(1, view.SaveCalls);
        Assert.Equal(1, view.RefreshCalls);
    }

    [Fact]
    public async Task DisconnectIdleTabsDisconnectsTheActiveTabAndRefreshesTheExplorer()
    {
        var profile = new Profile("Local", "localhost", "1521", "FREEPDB1", "demo",
            IdleDisconnectMinutes: 1);
        var workspace = new WorkspaceSession();
        workspace.Restore(new WorkspaceState(profile, Profiles: [profile]));
        var tab = new RecordingConnectionTab(profile, new TabConnection(profile, "connection string"));
        var view = new RecordingConnectionCoordinatorView(tab);
        var coordinator = CreateCoordinator(workspace, view,
            new RecordingConnectionDialogService(new ConnectionDialogResult([], null, null, null)));
        long now = Stopwatch.GetTimestamp();
        tab.Database.Execution.LastDatabaseActivity = now - Stopwatch.Frequency * 120;

        await coordinator.DisconnectIdleTabsAsync(now);

        Assert.Null(tab.Database.Current);
        Assert.Equal("Disconnected after 1 minutes of inactivity.", tab.Feedback);
        Assert.Equal(1, view.UpdateCalls);
        Assert.Equal(1, view.RefreshCalls);
    }

    private static ConnectionCoordinator CreateCoordinator(
        WorkspaceSession workspace,
        RecordingConnectionCoordinatorView view,
        RecordingConnectionDialogService dialog) =>
        new(workspace,
            new SavedConnectionConnector(new DatabaseConnectionAttempt(new PassThroughConnectionTester()), _ => "secret"),
            dialog,
            view);

    private sealed class RecordingConnectionDialogService(ConnectionDialogResult result) : IConnectionDialogService
    {
        public int ShowCalls { get; private set; }
        public Profile? PreferredProfile { get; private set; }

        public ConnectionDialogResult Show(
            IReadOnlyList<Profile> profiles,
            Profile? preferredProfile,
            string? defaultAliasDirectory)
        {
            ShowCalls++;
            PreferredProfile = preferredProfile;
            return result;
        }
    }

    private sealed class RecordingConnectionCoordinatorView(IConnectionTab? activeEditor) : IConnectionCoordinatorView
    {
        public IConnectionTab? ActiveEditor { get; private set; } = activeEditor;
        public IReadOnlyList<IConnectionTab> OpenEditors => ActiveEditor is { } editor ? [editor] : [];
        public bool IsClosingTabs { get; init; }
        public bool IsWindowLoaded { get; init; } = true;
        public int SaveCalls { get; private set; }
        public int UpdateCalls { get; private set; }
        public int RefreshCalls { get; private set; }
        public string? Status { get; private set; }

        public IConnectionTab AddEditorTab()
        {
            ActiveEditor = new RecordingConnectionTab(new Profile("New", "localhost", "1521", "FREEPDB1", "demo"));
            return ActiveEditor;
        }

        public bool IsEditorOpen(IConnectionTab editor) => OpenEditors.Contains(editor);
        public string UniqueTabTitle(string title, IConnectionTab? excluded) => title;
        public void UpdateConnectionControls() => UpdateCalls++;
        public Task RefreshExplorerAsync()
        {
            RefreshCalls++;
            return Task.CompletedTask;
        }
        public void SaveWorkspace() => SaveCalls++;
        public void ReportStatus(string message) => Status = message;
    }

    private sealed class RecordingConnectionTab(Profile profile, TabConnection? connection = null) : IConnectionTab
    {
        private string name = profile.Name;

        public TabConnectionState Database { get; } = new(profile, connection);
        public string Name => name;
        public bool CanSetDefaultTitle { get; private set; } = true;
        public string? Feedback { get; private set; }

        public void SetDefaultTitle(string title)
        {
            name = title;
            CanSetDefaultTitle = false;
        }

        public void SetFeedback(string message) => Feedback = message;
        public void Connect(TabConnection next) => Database.Connect(next);
        public void Disconnect() => Database.Disconnect();
        public void UpdateControls() { }
    }

    private sealed class PassThroughConnectionTester : IConnectionTester
    {
        public Task TestAsync(IDatabaseProvider provider, string connectionString) => Task.CompletedTask;
    }
}
