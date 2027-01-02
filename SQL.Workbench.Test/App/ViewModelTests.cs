using System.IO;
using System.Windows;
using SqlWorkbench.Favorites;
using SqlWorkbench.History;
using SqlWorkbench.Mvvm;
using SqlWorkbench.Plans;
using SqlWorkbench.Queries;
using SqlWorkbench.Connections;
using SqlWorkbench.DatabaseProviders;
using SqlWorkbench.Explorer;
using SqlWorkbench.Editor;
using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.DatabaseProviders.QueryExecution.Plans;
using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;
using SqlWorkbench.Workspace;
using SqlWorkbench.ViewModels;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed class ViewModelTests
{
    [Fact]
    public void MainWindowViewModelStartsWithoutConnectionSetupPrompt()
    {
        var viewModel = CreateMainWindowViewModel();

        Assert.Empty(viewModel.Status);
    }

    [Fact]
    public void MainWindowViewModelUpdatesThemeLabel()
    {
        var viewModel = CreateMainWindowViewModel();

        viewModel.ShowTheme(isDark: true);

        Assert.Equal("Light mode", viewModel.ThemeMenuLabel);
    }

    [Fact]
    public void MainWindowViewModelTogglesVimFromTheDisplayedSetting()
    {
        var actions = new FakeMainWindowViewActions();
        var viewModel = CreateMainWindowViewModel(actions);

        Assert.False(viewModel.IsVimModeEnabled);
        viewModel.ToggleVimModeCommand.Execute(null);
        Assert.Equal(true, actions.RequestedVimMode);

        viewModel.ShowVimMode(true);
        Assert.True(viewModel.IsVimModeEnabled);
        viewModel.ToggleVimModeCommand.Execute(null);
        Assert.Equal(false, actions.RequestedVimMode);
    }

    [Fact]
    public async Task MainWindowAndEditorTabCommandsUseTheirOwnActions()
    {
        var actions = new FakeMainWindowViewActions();
        var viewModel = CreateMainWindowViewModel(actions);

        await viewModel.ConnectionPicker.ManageConnectionsCommand.ExecuteAsync();
        viewModel.OpenWorkspaceMenuCommand.Execute(new object());
        viewModel.EditorTabs.NewTabCommand.Execute(null);
        await viewModel.EditorTabs.CloseTabCommand.ExecuteAsync();

        Assert.Equal(
            ["OpenConnections", "OpenWorkspaceMenu", "AddTab", "CloseTabs", "SaveWorkspace"],
            actions.Calls);
    }

    [Fact]
    public async Task EditorTabsViewModelOwnsTabCreationSelectionAndRemoval()
    {
        var actions = new FakeMainWindowViewActions();
        var viewModel = CreateMainWindowViewModel(actions);
        EditorTabsViewModel tabs = viewModel.EditorTabs;

        Assert.False(tabs.CloseTabCommand.CanExecute(null));
        tabs.NewTabCommand.Execute(null);

        EditorTabViewModel tab = Assert.Single(tabs.Tabs);
        Assert.Same(tab, tabs.SelectedTab);
        Assert.True(tabs.CloseTabCommand.CanExecute(null));

        await tabs.CloseEditorTabCommand.ExecuteAsync(tab);

        Assert.Empty(tabs.Tabs);
        Assert.Null(tabs.SelectedTab);
        Assert.False(tabs.CloseTabCommand.CanExecute(null));
        Assert.Equal(["AddTab", "CloseTabs", "SaveWorkspace"], actions.Calls);
    }

    [Fact]
    public async Task MainWindowViewModelKeepsTheRequestedTabWhenClosingOthers()
    {
        var actions = new FakeMainWindowViewActions();
        var viewModel = CreateMainWindowViewModel(actions);
        EditorTabsViewModel tabs = viewModel.EditorTabs;
        EditorTabViewModel keep = tabs.AddTab();
        tabs.AddTab();
        tabs.AddTab();

        await tabs.CloseOtherTabsCommand.ExecuteAsync(keep);

        Assert.Same(keep, Assert.Single(tabs.Tabs));
        Assert.Same(keep, tabs.SelectedTab);
        Assert.Equal(["AddTab", "AddTab", "AddTab", "CloseTabs", "SaveWorkspace"], actions.Calls);
    }

    [Fact]
    public async Task MainWindowAsyncCommandWaitsForItsActionToFinish()
    {
        var actions = new FakeMainWindowViewActions();
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connectionActions = new FakeConnectionActions(actions.Calls)
        {
            ManageConnectionsBehavior = () => completion.Task
        };
        var viewModel = CreateMainWindowViewModel(actions, connectionActions);

        Task command = viewModel.ConnectionPicker.ManageConnectionsCommand.ExecuteAsync();

        Assert.False(command.IsCompleted);
        completion.SetResult();
        await command;
        Assert.Equal(["OpenConnections"], actions.Calls);
    }

    [Fact]
    public void MainWindowViewModelKeepsScriptSavingOutOfWindowActions()
    {
        var actions = new FakeMainWindowViewActions();
        var viewModel = CreateMainWindowViewModel(actions);

        viewModel.OpenHistoryCommand.Execute(null);
        viewModel.OpenFavoritesCommand.Execute(null);
        viewModel.ToggleThemeCommand.Execute(null);
        viewModel.EditorTabs.OpenScriptCommand.Execute(null);
        viewModel.EditorTabs.NewTabCommand.Execute(null);
        viewModel.EditorTabs.SaveScriptCommand.Execute(null);

        Assert.Equal(["OpenHistory", "OpenFavorites", "ToggleTheme", "AddTab"], actions.Calls);
    }

    [Fact]
    public void MainWindowViewModelSavesTheSelectedTabAndPersistsWorkspace()
    {
        using var directory = new TemporaryDirectory();
        string path = Path.Combine(directory.Path, "query.sql");
        var actions = new FakeMainWindowViewActions();
        var interaction = new FakeWorkbenchInteraction { SaveFilePath = path };
        var viewModel = CreateMainWindowViewModel(actions, interaction: interaction);
        EditorTabViewModel tab = viewModel.EditorTabs.AddTab();
        tab.UpdateSqlText("select 1;");

        Assert.True(tab.IsModified);
        Assert.True(viewModel.EditorTabs.SaveScriptCommand.CanExecute(null));
        viewModel.EditorTabs.SaveScriptCommand.Execute(null);

        Assert.Equal("select 1;", File.ReadAllText(path));
        Assert.Equal(path, tab.FilePath);
        Assert.False(tab.IsModified);
        Assert.Equal("Saved query.sql.", viewModel.Status);
        Assert.Equal(["AddTab", "SaveWorkspace"], actions.Calls);
    }

    [Fact]
    public void MainWindowViewModelOpensScriptsAndSelectsAnAlreadyOpenFile()
    {
        using var directory = new TemporaryDirectory();
        string path = Path.Combine(directory.Path, "query.sql");
        File.WriteAllText(path, "select 1;");
        var actions = new FakeMainWindowViewActions();
        var interaction = new FakeWorkbenchInteraction { OpenFilePaths = [path, path] };
        var viewModel = CreateMainWindowViewModel(actions, interaction: interaction);

        viewModel.EditorTabs.OpenScriptCommand.Execute(null);

        EditorTabViewModel tab = Assert.Single(viewModel.EditorTabs.Tabs);
        Assert.Same(tab, viewModel.EditorTabs.SelectedTab);
        Assert.Equal("select 1;", tab.SqlText);
        Assert.Equal(path, tab.FilePath);
        Assert.Equal(["AddTab", "FocusEditor", "FocusEditor"], actions.Calls);
    }

    private sealed class FakeMainWindowViewActions : IMainWindowViewActions
    {
        public List<string> Calls { get; } = [];
        public bool? RequestedVimMode { get; private set; }

        public void OpenWorkspaceMenu(object? target) => Calls.Add("OpenWorkspaceMenu");
        public void OpenHistory() => Calls.Add("OpenHistory");
        public void OpenFavorites() => Calls.Add("OpenFavorites");
        public void ToggleTheme() => Calls.Add("ToggleTheme");
        public void SetVimModeEnabled(bool enabled) => RequestedVimMode = enabled;
    }

    private static MainWindowViewModel CreateMainWindowViewModel(
        FakeMainWindowViewActions? mainWindowViewActions = null,
        FakeConnectionActions? connections = null,
        FakeWorkbenchInteraction? interaction = null)
    {
        mainWindowViewActions ??= new FakeMainWindowViewActions();
        connections ??= new FakeConnectionActions(mainWindowViewActions.Calls);
        return new MainWindowViewModel(
            mainWindowViewActions,
            connections,
            new FakeEditorTabViewHost(mainWindowViewActions.Calls, () => connections.SelectedProfile),
            new ScriptDocumentService(interaction ?? new FakeWorkbenchInteraction()));
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        public TemporaryDirectory() => Directory.CreateDirectory(Path);

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }

    private sealed class FakeConnectionActions(List<string> calls) : IConnectionActions
    {
        public Profile? SelectedProfile { get; private set; }
        public Func<Task>? ManageConnectionsBehavior { get; init; }

        public Task OpenConnectionsAsync() => Record("OpenConnections", ManageConnectionsBehavior);
        public void ShowSavedConnections() => calls.Add("ShowSavedConnections");
        public Task ReconnectAsync() => Record("Reconnect");
        public Task AddConnectionAsync() => Record("AddConnection");

        public Task SelectConnectionAsync(Profile profile)
        {
            SelectedProfile = profile;
            return Record("SelectConnection");
        }

        private Task Record(string action, Func<Task>? behavior = null)
        {
            calls.Add(action);
            return behavior?.Invoke() ?? Task.CompletedTask;
        }
    }

    private sealed class FakeEditorTabViewHost(List<string> calls, Func<Profile?> selectedProfile) : IEditorTabViewHost
    {
        public EditorTab? SelectedEditor => null;

        public EditorTabViewModel CreateEditorTab(string sql, Profile? profile, bool inheritConnection)
        {
            calls.Add("AddTab");
            Profile connectionProfile = profile ?? selectedProfile() ?? new Profile("Local", "localhost", "1521", "FREEPDB1", "demo");
            return new EditorTabViewModel(new FakeEditorTabActions(), new TabConnectionState(connectionProfile, null), sql);
        }

        public void FocusEditor(EditorTabViewModel tab) => calls.Add("FocusEditor");

        public void RenameTab(EditorTabViewModel? tab) => calls.Add("RenameTab");

        public Task<IReadOnlyList<EditorTabViewModel>> CloseTabsAsync(
            IReadOnlyList<EditorTabViewModel> tabs,
            EditorTabViewModel? keep)
        {
            calls.Add("CloseTabs");
            return Task.FromResult(tabs);
        }

        public void SaveWorkspace() => calls.Add("SaveWorkspace");
    }

    [Fact]
    public async Task EditorTabViewModelRoutesCommandsToItsActionInterface()
    {
        var actions = new FakeEditorTabActions();
        var profile = new Profile("Local", "localhost", "1521", "FREEPDB1", "demo");
        var database = new TabConnectionState(profile, new TabConnection(profile, "unused"));
        database.Execution.GetSession(() => new PendingChangesSession());
        var viewModel = new EditorTabViewModel(actions, database);

        await viewModel.RunCommand.ExecuteAsync();
        await viewModel.RunWithStatsCommand.ExecuteAsync();
        await viewModel.RunScriptCommand.ExecuteAsync();
        viewModel.FormatCommand.Execute(null);
        await viewModel.ExplainCommand.ExecuteAsync();
        viewModel.CancelCommand.Execute(null);
        await viewModel.CommitCommand.ExecuteAsync();
        await viewModel.RollbackCommand.ExecuteAsync();
        await viewModel.ExportCommand.ExecuteAsync();
        await viewModel.FetchNextCommand.ExecuteAsync();
        await viewModel.FetchAllCommand.ExecuteAsync();

        Assert.Equal(
            ["Statement", "StatementWithStatistics", "Script", "Format", "Explain", "Cancel", "Commit", "Rollback", "Export", "FetchNext", "FetchAll"],
            actions.Calls);
    }

    [Fact]
    public async Task EditorTabViewModelRefreshesButtonStateWhenConnectionRuns()
    {
        var profile = new Profile("Local", "localhost", "1521", "FREEPDB1", "demo");
        var database = new TabConnectionState(profile, null);
        var viewModel = new EditorTabViewModel(new FakeEditorTabActions(), database);

        Assert.False(viewModel.CanRun);
        Assert.False(viewModel.RunCommand.CanExecute(null));

        database.Connect(new TabConnection(profile, "unused"));
        viewModel.Refresh();
        Assert.True(viewModel.CanRun);
        Assert.True(viewModel.RunCommand.CanExecute(null));

        var cancelAvailability = new List<bool>();
        viewModel.CancelCommand.CanExecuteChanged += (_, _) =>
            cancelAvailability.Add(viewModel.CancelCommand.CanExecute(null));

        await database.Execution.RunAsync(token =>
        {
            Assert.False(viewModel.CanRun);
            Assert.False(viewModel.CanEdit);
            Assert.True(viewModel.IsRunning);
            Assert.True(viewModel.CanCancel);
            Assert.False(viewModel.RunCommand.CanExecute(null));
            database.Execution.CancelOperation();
            Assert.True(token.IsCancellationRequested);
            Assert.False(viewModel.CancelCommand.CanExecute(null));
            return Task.CompletedTask;
        });

        Assert.Equal([true, false, false], cancelAvailability);
        Assert.True(viewModel.CanRun);
        Assert.False(viewModel.IsRunning);
        Assert.False(viewModel.CanCancel);
    }

    [Fact]
    public void BindParametersCommandValidatesAndReturnsTypedValues()
    {
        var viewModel = new BindParametersViewModel(["amount", "enabled"], "Local database");
        bool? accepted = null;
        viewModel.CloseRequested += value => accepted = value;

        viewModel.Parameters[0].Kind = BindValueKind.Number;
        viewModel.Parameters[0].Text = "12.5";
        viewModel.Parameters[1].IsNull = true;
        viewModel.ConfirmCommand.Execute(null);

        Assert.True(accepted);
        Assert.Equal(12.5m, viewModel.Values[0].Value);
        Assert.Equal(DBNull.Value, viewModel.Values[1].Value);
        Assert.Equal("Local database", viewModel.Target);
    }

    [Fact]
    public void BindParametersCommandKeepsDialogOpenForInvalidInput()
    {
        var viewModel = new BindParametersViewModel(["amount"], "Local database");
        bool closed = false;
        viewModel.CloseRequested += _ => closed = true;
        viewModel.Parameters[0].Kind = BindValueKind.Number;
        viewModel.Parameters[0].Text = "not a number";

        viewModel.ConfirmCommand.Execute(null);

        Assert.False(closed);
        Assert.Equal(":amount: enter a number using a decimal point.", viewModel.Error);
    }

    [Fact]
    public void HistoryViewModelAppliesCombinedFiltersAndReturnsTheSelection()
    {
        var first = new Profile("First", "localhost", "1521", "FREEPDB1", "demo");
        var second = first with { Name = "Second" };
        var date = new DateTime(2026, 12, 29);
        QueryHistoryEntry[] entries =
        [
            new(date, first, "SELECT 1", "Succeeded", TimeSpan.Zero),
            new(date.AddDays(-1), first, "SELECT 2", "Failed", TimeSpan.Zero),
            new(date, second, "SELECT 3", "Failed", TimeSpan.Zero)
        ];
        var viewModel = new QueryHistoryViewModel(entries);
        bool? saveAsFavorite = null;
        QueryHistoryEntry? opened = null;
        viewModel.OpenRequested += (entry, favorite) => { opened = entry; saveAsFavorite = favorite; };

        Assert.Equal(3, viewModel.Entries.Count);
        viewModel.SelectedConnection = entries[2].Target;
        viewModel.SelectedDate = date;
        viewModel.SearchText = "failed";

        Assert.Equal(entries[2], Assert.Single(viewModel.Entries));
        Assert.Equal(entries[2].Sql, viewModel.SqlPreview);
        viewModel.SaveAsFavoriteCommand.Execute(null);

        Assert.Equal(entries[2], opened);
        Assert.True(saveAsFavorite);
        viewModel.ClearDateCommand.Execute(null);
        Assert.Null(viewModel.SelectedDate);
    }

    [Fact]
    public void FavoritesViewModelFiltersSavesWithoutCredentialsAndRemovesConfirmedItems()
    {
        var interaction = new FakeWorkbenchInteraction { ConfirmResult = true };
        var profile = new Profile("Local", "localhost", "1521", "FREEPDB1", "demo", ProtectedPassword: "secret");
        var viewModel = new SqlFavoritesViewModel([new("Existing", "SELECT 1", null)], "SELECT 2", profile, interaction)
        {
            FavoriteName = "Daily report"
        };

        viewModel.SaveCommand.Execute(null);

        var saved = Assert.Single(viewModel.Favorites, favorite => favorite.Name == "Daily report");
        Assert.Equal("SELECT 2", saved.Sql);
        Assert.Null(saved.Connection?.ProtectedPassword);
        Assert.Same(saved, viewModel.SelectedFavorite);

        viewModel.SearchText = "existing";
        Assert.Equal("Existing", Assert.Single(viewModel.VisibleFavorites).Name);
        viewModel.SelectedFavorite = viewModel.VisibleFavorites[0];
        viewModel.RemoveCommand.Execute(null);
        Assert.DoesNotContain(viewModel.Favorites, favorite => favorite.Name == "Existing");
        Assert.Equal("Removed “Existing”.", viewModel.Feedback);
    }

    [Fact]
    public void ExecutionPlanViewModelExposesRootAndCopiesPlanText()
    {
        var interaction = new FakeWorkbenchInteraction();
        var step = new ExecutionPlanStep(1, null, "TABLE ACCESS", "FULL", "APP", "ORDERS", 8, 2, null, null);
        var viewModel = new ExecutionPlanViewModel("Query 1", "Local database",
            new ExecutionPlan([step], "plan text", true), interaction);

        Assert.Equal("Actual execution plan", viewModel.Heading);
        Assert.Equal("All result rows fetched.", viewModel.ScopeLabel);
        Assert.Same(step, viewModel.SelectedStep);

        viewModel.CopyPlanCommand.Execute(null);

        Assert.Equal("plan text", interaction.CopiedText);
        Assert.Equal("Plan text copied.", viewModel.Feedback);
    }

    [Fact]
    public void ConnectionViewModelLoadsProviderFieldsAndValidatesDuplicateNames()
    {
        var profile = new Profile("Existing", "localhost", "1433", "workbench_demo", "sa",
            Provider: BuiltInDatabaseIds.SqlServer, TrustServerCertificate: true);
        var viewModel = new ConnectionDialogViewModel([profile], profile, null, new FakeWorkbenchInteraction());

        Assert.Equal("SQL Server", viewModel.SelectedProvider.Name);
        Assert.True(viewModel.ShowsTrustServerCertificate);
        Assert.True(viewModel.TrustServerCertificate);
        Assert.False(viewModel.AliasSelection.HasAliases);

        viewModel.NewProfileCommand.Execute(null);
        viewModel.ProfileName = "Existing";
        viewModel.SaveProfileCommand.Execute(null);

        Assert.Contains("already exists", viewModel.Feedback, StringComparison.Ordinal);
        Assert.Single(viewModel.GetProfiles());
    }

    [Fact]
    public void ConnectionViewModelSelectsSavedAliasProfiles()
    {
        var direct = new Profile("Direct", "localhost", "15219", "FREEPDB1", "demo");
        var alias = direct with { Name = "TNS", ConnectionAlias = "STAGING", AliasDirectory = "C:\\tns" };
        var viewModel = new ConnectionDialogViewModel([direct, alias], alias, null, new FakeWorkbenchInteraction());

        Assert.Same(alias, viewModel.SelectedProfile);
        Assert.Equal("Oracle", viewModel.SelectedProvider.Name);
        Assert.True(viewModel.AliasSelection.UseAlias);
        Assert.Equal("STAGING", viewModel.AliasSelection.ConnectionAlias);
    }

    [Fact]
    public async Task ConnectionViewModelTestsAndConnectsThroughTheConnectionTester()
    {
        var profile = new Profile("Local", "localhost", "1521", "FREEPDB1", "demo");
        var tester = new FakeConnectionTester();
        var viewModel = new ConnectionDialogViewModel([profile], profile, null,
            new FakeWorkbenchInteraction(), tester)
        {
            Password = "secret",
            RememberPassword = false
        };

        await viewModel.TestConnectionCommand.ExecuteAsync();

        Assert.Equal("Connection succeeded.", viewModel.Feedback);
        Assert.Contains("secret", tester.ConnectionString, StringComparison.Ordinal);
        Assert.False(viewModel.IsBusy);

        bool? accepted = null;
        viewModel.CloseRequested += result => accepted = result;
        await viewModel.ConnectCommand.ExecuteAsync();

        Assert.True(accepted);
        Assert.Equal(profile.Name, viewModel.ConnectedProfile?.Name);
        Assert.Null(viewModel.ConnectedProfile?.ProtectedPassword);
        Assert.Equal(tester.ConnectionString, viewModel.ConnectionString);
        Assert.Equal(2, tester.Calls);
    }

    [Fact]
    public async Task ConnectionViewModelShowsTesterErrorsAndLeavesTheDialogOpen()
    {
        var profile = new Profile("Local", "localhost", "1521", "FREEPDB1", "demo");
        var tester = new FakeConnectionTester { Error = new InvalidOperationException("Server unavailable.") };
        var viewModel = new ConnectionDialogViewModel([profile], profile, null,
            new FakeWorkbenchInteraction(), tester)
        {
            Password = "secret"
        };
        bool closed = false;
        viewModel.CloseRequested += _ => closed = true;

        await viewModel.ConnectCommand.ExecuteAsync();

        Assert.Equal("Server unavailable.", viewModel.Feedback);
        Assert.False(viewModel.IsBusy);
        Assert.False(closed);
        Assert.Null(viewModel.ConnectedProfile);
    }

    [Fact]
    public async Task ConnectionViewModelRequiresPasswordBeforeTestingSavedProfile()
    {
        var profile = new Profile("Local", "localhost", "1521", "FREEPDB1", "demo");
        var tester = new FakeConnectionTester();
        var viewModel = new ConnectionDialogViewModel([profile], profile, null,
            new FakeWorkbenchInteraction(), tester);

        await viewModel.ConnectCommand.ExecuteAsync();

        Assert.Equal("Enter the password for this connection.", viewModel.Feedback);
        Assert.Equal(0, tester.Calls);
        Assert.False(viewModel.IsBusy);
        Assert.Null(viewModel.ConnectedProfile);
    }

    [Fact]
    public async Task SavedConnectionConnectorReadsThePasswordAndTestsTheBuiltConnection()
    {
        var profile = new Profile("Local", "localhost", "1521", "FREEPDB1", "demo", ProtectedPassword: "encrypted");
        var tester = new FakeConnectionTester();
        var connector = new SavedConnectionConnector(
            new DatabaseConnectionAttempt(tester),
            protectedPassword => protectedPassword == "encrypted" ? "secret" : throw new InvalidOperationException());

        string connectionString = await connector.ConnectAsync(profile);

        Assert.Equal(connectionString, tester.ConnectionString);
        Assert.Contains("secret", connectionString, StringComparison.Ordinal);
        Assert.Equal(1, tester.Calls);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            connector.ConnectAsync(profile with { ProtectedPassword = null }));
        Assert.Equal(1, tester.Calls);
    }

    [Fact]
    public void ObjectDetailsViewModelCopiesTheQualifiedName()
    {
        var interaction = new FakeWorkbenchInteraction();
        var connection = new TabConnection(
            new Profile("SQL Server", "localhost", "1433", "workbench_demo", "sa", Provider: BuiltInDatabaseIds.SqlServer),
            "unused");
        var viewModel = new ObjectDetailsViewModel(connection,
            new DatabaseObject("workbench_demo", "employees", "TABLE"), interaction);

        viewModel.CopyNameCommand.Execute(null);

        Assert.Equal(viewModel.QualifiedName, interaction.CopiedText);
        Assert.Equal("Qualified name copied.", viewModel.Feedback);
        Assert.True(viewModel.ShowIndexes);
        Assert.True(viewModel.ShowConstraints);
    }

    private sealed class FakeWorkbenchInteraction : IWorkbenchInteraction
    {
        public bool ConfirmResult { get; init; }
        public string? CopiedText { get; private set; }
        public string? SaveFilePath { get; init; }
        public IReadOnlyList<string> OpenFilePaths { get; init; } = [];

        public bool Confirm(string message, string title, MessageBoxButton buttons, MessageBoxImage image) => ConfirmResult;

        public void CopyText(string text) => CopiedText = text;

        public string? ChooseFile(string title, string filter, string? fileName = null) => null;

        public IReadOnlyList<string> ChooseFiles(string title, string filter) => OpenFilePaths;

        public string? ChooseSaveFile(string title, string filter, string defaultExtension, string fileName) => SaveFilePath;
    }

    private sealed class FakeConnectionTester : IConnectionTester
    {
        public Exception? Error { get; init; }
        public string? ConnectionString { get; private set; }
        public int Calls { get; private set; }

        public Task TestAsync(IDatabaseProvider provider, string connectionString)
        {
            Calls++;
            ConnectionString = connectionString;
            if (Error != null)
            {
                throw Error;
            }
            return Task.CompletedTask;
        }
    }

    private sealed class FakeEditorTabActions : IEditorTabActions
    {
        public List<string> Calls { get; } = [];

        public Task RunAsync(SqlRunMode mode)
        {
            Calls.Add(mode.ToString());
            return Task.CompletedTask;
        }

        public Task ExplainAsync() => Record("Explain");
        public void Format() => Calls.Add("Format");
        public void Cancel() => Calls.Add("Cancel");
        public Task FinishTransactionAsync(bool commit) => Record(commit ? "Commit" : "Rollback");
        public Task ExportAsync() => Record("Export");
        public Task FetchNextAsync() => Record("FetchNext");
        public Task FetchAllAsync() => Record("FetchAll");

        private Task Record(string action)
        {
            Calls.Add(action);
            return Task.CompletedTask;
        }
    }

    private sealed class PendingChangesSession : IQuerySession
    {
        public bool HasChanges => true;

        public Task<QueryResult> ExecuteAsync(SqlStatement statement, IReadOnlyList<QueryParameter> binds,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Dispose()
        {
        }
    }
}
