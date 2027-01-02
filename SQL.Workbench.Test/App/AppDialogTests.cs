using System.Collections.ObjectModel;
using SqlWorkbench.Connections;
using SqlWorkbench;
using SqlWorkbench.ViewModels;
using SqlWorkbench.Editor;
using SqlWorkbench.Appearance;
using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.DatabaseProviders;
using SqlWorkbench.QueryEditing;
using SqlWorkbench.Queries;
using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;
using SqlWorkbench.DatabaseProviders.QueryExecution.Plans;
using SqlWorkbench.Explorer;
using SqlWorkbench.Workspace;
using System.Data;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Xunit;
using Button = Wpf.Ui.Controls.Button;

namespace SqlWorkbench.AppTests;

public sealed partial class WorkbenchSmokeTests
{
    private static readonly string[] CopyNameFeedbackMessages =
        ["Qualified name copied.", "Could not access the clipboard. Try again."];

    [Fact]
    public Task FavoriteWindowFiltersAndSavesWithoutPersistingPasswords() => RunOnUiAsync(() =>
    {
        var profile = new Profile("Local demo", "localhost", "15219", "FREEPDB1", "demo", "secret");
        SqlFavorite[] favorites =
        [
            new("Alpha", "SELECT 1", profile),
            new("Beta report", "SELECT 2", null)
        ];
        var window = new SqlFavoritesWindow(favorites, "SELECT 3", profile);
        try
        {
            window.Show();
            var entries = Assert.IsType<DataGrid>(window.FindName("Entries"));
            var search = Assert.IsType<TextBox>(window.FindName("Search"));
            var preview = Assert.IsType<TextBox>(window.FindName("Preview"));
            Assert.Equal(Visibility.Visible, Assert.IsType<StackPanel>(window.FindName("SavePanel")).Visibility);

            search.Text = "beta";

            Assert.Equal("SELECT 2", preview.Text);
            Assert.Single(entries.Items);
            Assert.True(Assert.IsType<Button>(window.FindName("OpenButton")).IsEnabled);

            Assert.IsType<TextBox>(window.FindName("FavoriteName")).Text = "Gamma";
            Invoke(FindButton(window, "Save favorite"));

            var saved = Assert.Single(window.Favorites, favorite => favorite.Name == "Gamma");
            Assert.Null(saved.Connection!.ProtectedPassword);
            Assert.Equal("Saved “Gamma”.", Assert.IsType<TextBlock>(window.FindName("Feedback")).Text);
            Assert.Equal("Gamma", Assert.IsType<SqlFavorite>(entries.SelectedItem).Name);

            Assert.IsType<TextBox>(window.FindName("FavoriteName")).Text = "gamma";
            Invoke(FindButton(window, "Save favorite"));
            Assert.Equal("A favorite with that name already exists.", Assert.IsType<TextBlock>(window.FindName("Feedback")).Text);

            Assert.IsType<TextBox>(window.FindName("FavoriteName")).Text = "  ";
            Invoke(FindButton(window, "Save favorite"));
            Assert.Equal("Enter a name for this favorite.", Assert.IsType<TextBlock>(window.FindName("Feedback")).Text);
        }
        finally
        {
            window.Close();
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task FavoriteWindowOpensTheSelectedFavorite() => RunOnUiAsync(() =>
    {
        var favorite = new SqlFavorite("Daily report", "SELECT 42", null);
        var window = new SqlFavoritesWindow([favorite], null, null);
        Button open = FindButton(window, "Open in new tab");
        Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => Invoke(open)));

        Assert.True(window.ShowDialog());
        Assert.Equal(favorite, window.SelectedFavorite);
        Assert.Equal(Visibility.Collapsed, Assert.IsType<StackPanel>(window.FindName("SavePanel")).Visibility);
        return Task.CompletedTask;
    });

    [Fact]
    public Task HistoryDatePickerAndClearButtonUpdateTheFilter() => RunOnUiAsync(() =>
    {
        var profile = new Profile("Local", "localhost", "1521", "FREEPDB1", "demo");
        var date = new DateTime(2026, 12, 29);
        var entries = new[]
        {
            new QueryHistoryEntry(date, profile, "SELECT 1", "Succeeded", TimeSpan.Zero),
            new QueryHistoryEntry(date.AddDays(-1), profile, "SELECT 2", "Failed", TimeSpan.Zero)
        };
        var window = new QueryHistoryWindow(entries);
        try
        {
            window.Show();
            var calendar = Assert.IsType<Calendar>(window.FindName("StartedOn"));
            var popup = Assert.IsType<System.Windows.Controls.Primitives.Popup>(window.FindName("DatePopup"));
            var dateButton = Assert.IsType<Button>(window.FindName("DateButton"));
            var grid = Assert.IsType<DataGrid>(window.FindName("Entries"));

            Invoke(dateButton);
            calendar.SelectedDate = date;

            Assert.False(popup.IsOpen);
            Assert.Equal("2026-12-29", dateButton.Content);
            Assert.Single(grid.Items);

            Invoke(FindButton(window, "Clear date"));

            Assert.Null(calendar.SelectedDate);
            Assert.Equal("Any date", dateButton.Content);
            Assert.Equal(2, grid.Items.Count);
        }
        finally
        {
            window.Close();
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task HistoryFavoriteActionReturnsTheSelectedEntry() => RunOnUiAsync(() =>
    {
        var profile = new Profile("Local", "localhost", "1521", "FREEPDB1", "demo");
        var entry = new QueryHistoryEntry(DateTime.Today, profile, "SELECT 42", "Succeeded", TimeSpan.Zero);
        var window = new QueryHistoryWindow([entry]);
        Button favorite = FindButton(window, "Save as favorite…");
        Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => Invoke(favorite)));

        Assert.True(window.ShowDialog());
        Assert.True(window.SaveSelectedAsFavorite);
        Assert.Equal(entry, window.SelectedEntry);
        return Task.CompletedTask;
    });

    [Fact]
    public Task HistoryMenuOpensSavedSqlInANewTab() => RunOnUiAsync(() =>
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.HistoryMenu.");
        string workspaceFile = Path.Combine(directory.FullName, "workspace.json");
        var profile = new Profile("Local", "localhost", "1521", "FREEPDB1", "demo");
        var entry = new QueryHistoryEntry(DateTime.Today, profile, "SELECT 42 FROM dual", "Succeeded", TimeSpan.Zero);
        new QueryHistoryStore(Path.ChangeExtension(workspaceFile, ".history.json")).Append(entry);
        var window = new MainWindow(workspaceFile) { ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
        try
        {
            window.Show();
            var tabs = Assert.IsType<TabControl>(window.FindName("Tabs"));
            var workspaceButton = FindButton(window, "Workspace ▾");
            var menu = Assert.IsType<ContextMenu>(workspaceButton.ContextMenu);
            var historyItem = Assert.Single(menu.Items.OfType<MenuItem>(), item => Equals(item.Header, "History…"));
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                var historyWindow = Assert.Single(Application.Current.Windows.OfType<QueryHistoryWindow>());
                Invoke(FindButton(historyWindow, "Open SQL in new tab"));
            }));

            Assert.NotNull(workspaceButton.Command);
            workspaceButton.Command.Execute(workspaceButton.CommandParameter);
            Assert.NotNull(historyItem.Command);
            historyItem.Command.Execute(historyItem.CommandParameter);

            Assert.Equal(2, tabs.Items.Count);
            var selected = Assert.IsType<TabItem>(tabs.SelectedItem);
            var editor = Assert.IsType<EditorTab>(selected.Tag);
            Assert.Equal(entry.Sql, editor.Sql.Text);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task HistoryReadFailureIsShownInTheMainWindow() => RunOnUiAsync(() =>
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.HistoryReadError.");
        string workspaceFile = Path.Combine(directory.FullName, "workspace.json");
        Directory.CreateDirectory(Path.ChangeExtension(workspaceFile, ".history.json"));
        var window = new MainWindow(workspaceFile) { ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
        try
        {
            Assert.IsType<MainWindowViewModel>(window.DataContext).OpenHistoryCommand.Execute(null);

            Assert.StartsWith("Could not read query history.", Assert.IsType<TextBlock>(window.FindName("Status")).Text,
                StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task FavoritesMenuOpensSavedSqlInANewTab() => RunOnUiAsync(() =>
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.FavoritesMenu.");
        string workspaceFile = Path.Combine(directory.FullName, "workspace.json");
        var favorite = new SqlFavorite("Daily report", "SELECT 42 FROM dual", null);
        new WorkspaceStore(workspaceFile).Save(new WorkspaceState(null, Favorites: [favorite]));
        var window = new MainWindow(workspaceFile) { ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
        try
        {
            window.Show();
            var tabs = Assert.IsType<TabControl>(window.FindName("Tabs"));
            var workspaceButton = FindButton(window, "Workspace ▾");
            var menu = Assert.IsType<ContextMenu>(workspaceButton.ContextMenu);
            var favoritesItem = Assert.Single(menu.Items.OfType<MenuItem>(), item => Equals(item.Header, "Favorites…"));
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                var favoritesWindow = Assert.Single(Application.Current.Windows.OfType<SqlFavoritesWindow>());
                Invoke(FindButton(favoritesWindow, "Open in new tab"));
            }));

            Assert.NotNull(workspaceButton.Command);
            workspaceButton.Command.Execute(workspaceButton.CommandParameter);
            Assert.Same(window.DataContext, menu.DataContext);
            Assert.Same(window.DataContext, favoritesItem.DataContext);
            Assert.NotNull(favoritesItem.Command);
            favoritesItem.Command.Execute(favoritesItem.CommandParameter);

            Assert.Equal(2, tabs.Items.Count);
            var editor = Assert.IsType<EditorTab>(Assert.IsType<TabItem>(tabs.SelectedItem).Tag);
            Assert.Equal(favorite.Sql, editor.Sql.Text);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task AutomaticCompletionStopsWithoutAQualifier() => RunOnUiAsync(async () =>
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.Completion.");
        var window = new MainWindow(Path.Combine(directory.FullName, "workspace.json"))
        { ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
        try
        {
            window.Show();
            var tabs = Assert.IsType<TabControl>(window.FindName("Tabs"));
            var editor = Assert.IsType<EditorTab>(Assert.IsType<TabItem>(tabs.SelectedItem).Tag);
            editor.Sql.Text = "SELECT ";
            editor.Sql.CaretOffset = editor.Sql.Text.Length;

            await ShowCompletionAsync(window, editor, automatic: true);

            Assert.Null(editor.Completion);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    });

    [Fact]
    public Task ThemeToggleAndEditorZoomUpdateTheWorkspace() => RunOnUiAsync(() =>
    {
        bool originalTheme = WorkbenchTheme.IsDark;
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.Theme.");
        string workspaceFile = Path.Combine(directory.FullName, "workspace.json");
        var window = new MainWindow(workspaceFile) { ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
        try
        {
            window.Show();
            Assert.IsType<MainWindowViewModel>(window.DataContext).ToggleThemeCommand.Execute(null);
            Assert.Equal(!originalTheme, WorkbenchTheme.IsDark);
            Assert.Equal(WorkbenchTheme.IsDark ? "Light mode" : "Dark mode",
                Assert.IsType<MainWindowViewModel>(window.DataContext).ThemeMenuLabel);

            var tabs = Assert.IsType<TabControl>(window.FindName("Tabs"));
            var editor = Assert.IsType<EditorTab>(Assert.IsType<TabItem>(tabs.SelectedItem).Tag);
            var adjustZoom = typeof(MainWindow).GetMethod("AdjustEditorZoom", BindingFlags.Instance | BindingFlags.NonPublic)!;
            for (int index = 0; index < 30; index++)
            {
                adjustZoom.Invoke(window, [1]);
            }
            Assert.Equal(36, editor.Sql.FontSize);
            for (int index = 0; index < 50; index++)
            {
                adjustZoom.Invoke(window, [-1]);
            }
            Assert.Equal(10, editor.Sql.FontSize);
        }
        finally
        {
            window.Close();
            WorkbenchTheme.Apply(originalTheme);
            directory.Delete(recursive: true);
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task ResultCountUsesThemeMutedTextInDarkMode() => RunOnUiAsync(() =>
    {
        bool originalTheme = WorkbenchTheme.IsDark;
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.ResultCountTheme.");
        var window = new MainWindow(Path.Combine(directory.FullName, "workspace.json"))
        {
            ShowActivated = false,
            ShowInTaskbar = false,
            Opacity = 0
        };
        try
        {
            WorkbenchTheme.Apply(true);
            window.Show();
            var tabs = Assert.IsType<TabControl>(window.FindName("Tabs"));
            var editor = Assert.IsType<EditorTab>(Assert.IsType<TabItem>(tabs.SelectedItem).Tag);
            var resultCount = Assert.IsType<TextBlock>(editor.Results.FindName("resultCount"));

            Assert.Same(Application.Current.Resources["WorkbenchMutedText"], resultCount.Foreground);
        }
        finally
        {
            window.Close();
            WorkbenchTheme.Apply(originalTheme);
            directory.Delete(recursive: true);
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task ObjectDetailsShowsTabsSupportedByTheDatabaseAndObjectType() => RunOnUiAsync(() =>
    {
        var profile = new Profile("SQL Server demo", "127.0.0.1", "14339", "workbench_demo", "sa",
            Provider: "SQL Server", TrustServerCertificate: true);
        var connection = new TabConnection(profile, "unused");
        var table = new ObjectDetailsWindow(connection, new DatabaseObject("workbench_demo", "employees", "TABLE"));
        try
        {
            table.Show();
            Assert.Contains("employees", Assert.IsType<TextBlock>(table.FindName("Heading")).Text, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(Visibility.Visible, Assert.IsType<TabItem>(table.FindName("ConstraintsTab")).Visibility);
            Assert.Equal(Visibility.Visible, Assert.IsType<TabItem>(table.FindName("IndexesTab")).Visibility);
            Invoke(FindButton(table, "Copy name"));
            Assert.Contains(Assert.IsType<TextBlock>(table.FindName("Feedback")).Text, CopyNameFeedbackMessages);
        }
        finally
        {
            table.Close();
        }
        var view = new ObjectDetailsWindow(connection, new DatabaseObject("workbench_demo", "department_summary", "VIEW"));
        try
        {
            view.Show();
            Assert.Equal(Visibility.Collapsed, Assert.IsType<TabItem>(view.FindName("IndexesTab")).Visibility);
            Assert.Equal(Visibility.Visible, Assert.IsType<TabItem>(view.FindName("ConstraintsTab")).Visibility);
        }
        finally
        {
            view.Close();
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task EditorTabViewsSynchronizeViewModelsWithWpfTabs() => RunOnUiAsync(() =>
    {
        var tabs = new TabControl();
        var editorViews = new EditorTabViewHost(() => tabs, (_, _, _) => throw new NotSupportedException(),
            (_, _) => Task.FromResult<IReadOnlyList<EditorTabViewModel>>([]), () => { });
        var viewModels = new ObservableCollection<EditorTabViewModel>();
        viewModels.CollectionChanged += (_, change) => editorViews.Synchronize(change);
        EditorTabViewModel first = CreateTabViewModel("Query 1");
        EditorTabViewModel second = CreateTabViewModel("Query 2");

        viewModels.Add(first);
        viewModels.Add(second);
        editorViews.Select(first);

        Assert.Same(editorViews.Get(first), editorViews.SelectedEditor);
        Assert.True(editorViews.Contains(editorViews.Get(first)));

        viewModels.Move(1, 0);
        Assert.Equal([editorViews.Get(second).Tab, editorViews.Get(first).Tab], tabs.Items.Cast<TabItem>());

        EditorTabViewModel replacement = CreateTabViewModel("Query 3");
        EditorTab removedEditor = editorViews.Get(first);
        EditorTab replacementEditor = editorViews.Get(replacement);
        viewModels[1] = replacement;
        Assert.False(editorViews.Contains(removedEditor));
        Assert.Equal([second, replacement], viewModels);

        viewModels.RemoveAt(0);
        Assert.Equal([replacement], viewModels);

        viewModels.Clear();

        Assert.Empty(tabs.Items);
        Assert.Null(editorViews.SelectedEditor);
        Assert.False(editorViews.Contains(replacementEditor));
        return Task.CompletedTask;

        EditorTabViewModel CreateTabViewModel(string name)
        {
            var editor = new EditorTab("select 1", name, 14, new TabConnectionState(null, null));
            var tabViewModel = new EditorTabViewModel(new NoOpEditorTabActions(), editor.Database, editor.Sql.Text, editor.Name);
            editor.SetViewModel(tabViewModel);
            editorViews.Register(tabViewModel, editor);
            return tabViewModel;
        }
    });

    [Fact]
    public Task EditorTabCloseCoordinatorKeepsEarlierClosuresWhenLaterTabIsCancelled() => RunOnUiAsync(async () =>
    {
        EditorTab first = CreateEditor("First");
        EditorTab second = CreateEditor("Second");
        var interaction = new RecordingEditorTabCloseInteraction([true, false]);
        var coordinator = new EditorTabCloseCoordinator(interaction);

        IReadOnlyList<EditorTabViewModel> closed = await coordinator.CloseAsync([first, second]);

        Assert.Same(first.ViewModel, Assert.Single(closed));
        Assert.Same(second, interaction.SelectedEditor);
        Assert.Equal(2, interaction.ConfirmationCount);
        Assert.False(coordinator.IsClosing);

        static EditorTab CreateEditor(string name)
        {
            var editor = new EditorTab("select 1", name, 14, new TabConnectionState(null, null));
            editor.SetViewModel(new EditorTabViewModel(new NoOpEditorTabActions(), editor.Database, editor.Sql.Text, name));
            return editor;
        }
    });

    [Fact]
    public Task EditorTabCloseCoordinatorReportsBusyWorkWithoutStartingClose() => RunOnUiAsync(async () =>
    {
        var editor = new EditorTab("select 1", "Busy", 14, new TabConnectionState(null, null));
        using var operationStarted = new ManualResetEventSlim();
        var finishOperation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task operation = editor.ExecutionState.RunAsync(async _ =>
        {
            operationStarted.Set();
            await finishOperation.Task;
        });
        Assert.True(operationStarted.Wait(TimeSpan.FromSeconds(5)));
        var interaction = new RecordingEditorTabCloseInteraction([true]);
        var coordinator = new EditorTabCloseCoordinator(interaction);

        IReadOnlyList<EditorTabViewModel> closed = await coordinator.CloseAsync([editor]);

        finishOperation.SetResult();
        await operation;
        Assert.Empty(closed);
        Assert.Equal("Finish or cancel active work before closing these tabs.", interaction.Status);
        Assert.Equal(0, interaction.ConfirmationCount);
        Assert.False(coordinator.IsClosing);
    });

    [Fact]
    public Task EditorTabUpdatesControlsConnectionStateAndFormattingFeedback() => RunOnUiAsync(() =>
    {
        var profile = new Profile("Local", "localhost", "1521", "FREEPDB1", "demo");
        var editor = new EditorTab("select 1 from dual", "Query 1", 15, new TabConnectionState(profile, null));
        using var rows = new DataTable();
        rows.Columns.Add("VALUE", typeof(int));
        rows.Rows.Add(1);
        editor.SetViewModel(new EditorTabViewModel(new NoOpEditorTabActions(), editor.Database, editor.Sql.Text, editor.Name));
        try
        {
            editor.Sql.Text = "select 2 from dual";
            Assert.Equal("select 2 from dual", editor.ViewModel!.SqlText);
            Assert.True(editor.ViewModel.IsModified);
            editor.Sql.Text = "select 1 from dual";
            Assert.False(editor.ViewModel.IsModified);

            editor.UpdateControls();
            Assert.NotNull(editor.Execute.Command);
            Assert.False(editor.Execute.Command.CanExecute(null));
            Assert.False(editor.Execute.IsEnabled);
            Assert.False(editor.Explain.IsEnabled);
            Assert.Equal(Visibility.Collapsed, editor.Cancel.Visibility);

            editor.Results.ShowQueryResult(new QueryResult(rows, false, null), editor.Sql.Text);
            editor.Connect(new TabConnection(profile, "unused"));
            editor.UpdateControls();
            Assert.True(editor.Execute.IsEnabled);
            Assert.True(editor.Explain.IsEnabled);
            Assert.Same(rows, editor.Results.Table);

            editor.FormatSql();
            Assert.Equal("SQL formatted.", editor.Results.Feedback);
            editor.FormatSql();
            Assert.Equal("SQL is already formatted.", editor.Results.Feedback);
            editor.Sql.Text = "";
            editor.FormatSql();
            Assert.Equal("SQL is already formatted.", editor.Results.Feedback);

            editor.Format.IsEnabled = false;
            editor.FormatSql();
            Assert.Equal("SQL is already formatted.", editor.Results.Feedback);

            editor.Connect(new TabConnection(profile with { Name = "Other" }, "unused"));
            Assert.Null(editor.Results.Table);
            editor.Disconnect();
            editor.UpdateControls();
            Assert.False(editor.Execute.IsEnabled);
            Assert.Equal(Visibility.Collapsed, editor.Cancel.Visibility);
        }
        finally
        {
            editor.ExecutionState.Dispose();
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task TransactionCommandsCommitAndReportTheResult() => RunOnUiAsync(async () =>
    {
        var editor = CreateEditorWithPendingSession(out var session);
        try
        {
            Assert.True(await EditorTransactionCommands.FinishAsync(editor, commit: true));

            Assert.True(session.WasCommitted);
            Assert.Equal("Committed.", editor.Results.Feedback);
        }
        finally
        {
            editor.ExecutionState.Dispose();
        }
    });

    [Fact]
    public Task TransactionCommandsReportACommitFailureAndKeepTheTransaction() => RunOnUiAsync(async () =>
    {
        var editor = CreateEditorWithPendingSession(out var session);
        session.FinishError = new InvalidOperationException("Connection lost.");
        try
        {
            Assert.False(await EditorTransactionCommands.FinishAsync(editor, commit: true));

            Assert.True(session.HasChanges);
            Assert.Equal("Transaction outcome could not be confirmed. Connection lost.", editor.Results.Feedback);
        }
        finally
        {
            editor.ExecutionState.Dispose();
        }
    });

    [Fact]
    public Task TransactionCommandsExplainWhenRollbackOnlyClearsLocalState() => RunOnUiAsync(async () =>
    {
        var editor = CreateEditorWithPendingSession(out var session);
        session.LastRollbackWasLocal = true;
        try
        {
            Assert.True(await EditorTransactionCommands.FinishAsync(editor, commit: false));

            Assert.False(session.HasChanges);
            Assert.Equal(EditorTransactionCommands.RollbackFeedback(clearedLocally: true), editor.Results.Feedback);
        }
        finally
        {
            editor.ExecutionState.Dispose();
        }
    });

    [Fact]
    public Task CompletionItemReplacesTextAndPlacesTheCaret() => RunOnUiAsync(() =>
    {
        var completion = new AvalonCompletionItem(new SqlCompletionItem("employee_id", "employee_id", "Column",
            5, "EMPLOYEE_ID", CaretFromEnd: 2));
        var editor = new TextEditor { Text = "SELECT em" };

        Assert.Null(completion.Image);
        Assert.Equal("employee_id", completion.Text);
        Assert.Equal(5, completion.Priority);
        Assert.Equal("EMPLOYEE_ID", completion.Content);
        Assert.Equal("Column", completion.Description);

        completion.Complete(editor.TextArea, new TextSegment { StartOffset = 7, Length = 2 }, EventArgs.Empty);

        Assert.Equal("SELECT employee_id", editor.Text);
        Assert.Equal(editor.Text.Length - 2, editor.CaretOffset);
        return Task.CompletedTask;
    });

    [Fact]
    public Task RunShortcutExplainsWhenTheTabHasNoSavedConnection() => RunOnUiAsync(async () =>
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.KeyboardShortcut.");
        var window = new MainWindow(Path.Combine(directory.FullName, "workspace.json"))
        {
            ShowActivated = false,
            ShowInTaskbar = false,
            Opacity = 0
        };
        try
        {
            window.Show();
            var tabs = Assert.IsType<TabControl>(window.FindName("Tabs"));
            var editor = Assert.IsType<EditorTab>(Assert.IsType<TabItem>(tabs.SelectedItem).Tag);
            var coordinator = Assert.IsType<EditorKeyboardCoordinator>(typeof(MainWindow)
                .GetField("editorKeyboardCoordinator", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(window));
            editor.Vim.SetEnabled(true);
            Assert.True(editor.Vim.HandleKey(Key.I, ModifierKeys.None));

            bool handled = await coordinator.HandleAsync(new EditorKeyboardInput(
                Key.Enter, Key.None, ModifierKeys.Control, editor, IsSqlEditorFocused: true));

            Assert.True(handled);
            Assert.True(editor.Vim.IsNormal);
            Assert.Equal("Choose a saved database connection for this tab.", editor.Results.Feedback);

            var focusCoordinator = Assert.IsType<ExplorerFocusCoordinator>(typeof(MainWindow)
                .GetField("explorerFocusCoordinator", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(window));
            Assert.True(focusCoordinator.HandleWindowCommand(editor, editorFocused: true, Key.W, ModifierKeys.Control));
            Assert.True(focusCoordinator.HandleWindowCommand(editor, editorFocused: true, Key.J, ModifierKeys.None));
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    });

    [Fact]
    public Task BindDialogDisplaysAnInvalidValueError() => RunOnUiAsync(() =>
    {
        var window = new BindParametersWindow(["amount"], "local database");
        try
        {
            window.Show();
            var input = Assert.IsType<BindParameterInput>(Assert.Single(
                Assert.IsType<IEnumerable<BindParameterInput>>(
                    Assert.IsType<DataGrid>(window.FindName("Parameters")).ItemsSource!, exactMatch: false)));
            input.Kind = BindValueKind.Number;
            input.Text = "not a number";

            Invoke(FindButton(window, "Run"));

            Assert.Equal(":amount: enter a number using a decimal point.",
                Assert.IsType<TextBlock>(window.FindName("ErrorText")).Text);
            Assert.Empty(window.Values);
        }
        finally
        {
            window.Close();
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task ExecutionPlanWindowDisplaysEstimatedAndActualPlanDetails() => RunOnUiAsync(() =>
    {
        var step = new ExecutionPlanStep(1, null, "INDEX", "RANGE SCAN", "HR", "EMPLOYEES", 4, 2.5m,
            "EMPLOYEE_ID = 1", null, ActualRows: 1, Buffers: 3, IsActual: true);
        var plan = new ExecutionPlan([step], "plan text", IsActual: true);
        var owner = new Window { ShowInTaskbar = false, Opacity = 0 };
        try
        {
            owner.Show();
            new WpfQueryExecutionUi(owner).ShowExecutionPlan("SQL 1", "local database", plan);
            var window = Assert.IsType<ExecutionPlanWindow>(Assert.Single(owner.OwnedWindows.Cast<Window>()));
            Assert.Same(owner, window.Owner);
            Assert.Equal("Actual execution plan", Assert.IsType<TextBlock>(window.FindName("PlanHeading")).Text);
            Assert.Equal("All result rows fetched.", Assert.IsType<TextBlock>(window.FindName("ScopeLabel")).Text);
            Assert.Equal(Visibility.Visible, Assert.IsType<TextBlock>(window.FindName("ScopeLabel")).Visibility);
            Assert.Equal("local database", Assert.IsType<TextBlock>(window.FindName("TargetLabel")).Text);
            Assert.Equal("plan text", Assert.IsType<TextBox>(window.FindName("PlanText")).Text);
            Assert.Equal("SQL 1", window.Title.Split(" · ")[1]);
            Invoke(FindButton(window, "Copy plan text"));
            var escape = new KeyEventArgs(Keyboard.PrimaryDevice,
                PresentationSource.FromVisual(window) ?? throw new InvalidOperationException(),
                Environment.TickCount, Key.Escape)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent
            };
            window.RaiseEvent(escape);
            Assert.True(escape.Handled);
            Assert.False(window.IsVisible);
        }
        finally
        {
            owner.Close();
        }

        var estimated = new ExecutionPlanWindow("SQL 2", "local database", new ExecutionPlan([], "estimated"));
        try
        {
            estimated.Show();
            Assert.Equal("Estimated execution plan", Assert.IsType<TextBlock>(estimated.FindName("PlanHeading")).Text);
            Assert.Equal(Visibility.Collapsed, Assert.IsType<TextBlock>(estimated.FindName("ScopeLabel")).Visibility);
            Assert.Empty(Assert.IsType<IEnumerable<ExecutionPlanStep>>(
                Assert.IsType<TreeView>(estimated.FindName("Steps")).ItemsSource, exactMatch: false));
        }
        finally
        {
            estimated.Close();
        }
        return Task.CompletedTask;
    });

    private static Task ShowCompletionAsync(MainWindow window, EditorTab editor, bool automatic) =>
        Assert.IsType<SqlCompletionCoordinator>(typeof(MainWindow)
            .GetField("completionCoordinator", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(window)).ShowAsync(editor, automatic);

    private static Task RespondToOwnedMessageBoxAsync(Window owner, string title, MessageBoxResult response)
    {
        nint ownerHandle = new WindowInteropHelper(owner).EnsureHandle();
        uint thread = GetCurrentThreadId();
        return Task.Run(async () =>
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (true)
            {
                bool sent = false;
                var text = new char[64];
                EnumThreadWindows(thread, (handle, _) =>
                {
                    const uint ownerCommand = 4;
                    const uint command = 0x0111;
                    if (GetWindow(handle, ownerCommand) != ownerHandle)
                    {
                        return true;
                    }
                    int length = GetWindowText(handle, text, text.Length);
                    if (!text.AsSpan(0, length).SequenceEqual(title))
                    {
                        return true;
                    }

                    sent = PostMessage(handle, command, (nint)response, 0);
                    return !sent;
                }, 0);
                if (sent)
                {
                    return;
                }
                await Task.Delay(30, timeout.Token);
            }
        });
    }

    private sealed class NoOpEditorTabActions : IEditorTabActions
    {
        public Task RunAsync(SqlRunMode mode) => Task.CompletedTask;
        public Task ExplainAsync() => Task.CompletedTask;
        public void Format() { }
        public void Cancel() { }
        public Task FinishTransactionAsync(bool commit) => Task.CompletedTask;
        public Task ExportAsync() => Task.CompletedTask;
        public Task FetchNextAsync() => Task.CompletedTask;
        public Task FetchAllAsync() => Task.CompletedTask;
    }

    private sealed class RecordingEditorTabCloseInteraction(IEnumerable<bool> decisions) : IEditorTabCloseInteraction
    {
        private readonly Queue<bool> decisions = new(decisions);

        public EditorTab? SelectedEditor { get; private set; }
        public string? Status { get; private set; }
        public int ConfirmationCount { get; private set; }

        public Task<bool> CanCloseAsync(EditorTab editor)
        {
            ConfirmationCount++;
            return Task.FromResult(decisions.Dequeue());
        }

        public void Select(EditorTab editor) => SelectedEditor = editor;
        public void ShowStatus(string message) => Status = message;
    }

    private static EditorTab CreateEditorWithPendingSession(out TestTransactionSession session)
    {
        var profile = new Profile("Local", "localhost", "1521", "FREEPDB1", "demo");
        var database = new TabConnectionState(profile, new TabConnection(profile, "unused"));
        var pendingSession = new TestTransactionSession();
        session = pendingSession;
        database.Execution.GetSession(() => pendingSession);
        var editor = new EditorTab("select 1 from dual", "Query 1", 15, database);
        editor.SetViewModel(new EditorTabViewModel(new NoOpEditorTabActions(), database, editor.Sql.Text, editor.Name));
        return editor;
    }

    private sealed class TestTransactionSession : IQuerySession
    {
        public bool HasChanges { get; private set; } = true;
        public bool WasCommitted { get; private set; }
        public bool LastRollbackWasLocal { get; set; }
        public Exception? FinishError { get; set; }

        public Task<QueryResult> ExecuteAsync(SqlStatement statement, IReadOnlyList<QueryParameter> binds,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task FinishAsync(bool commit)
        {
            if (FinishError != null)
            {
                return Task.FromException(FinishError);
            }
            WasCommitted = commit;
            HasChanges = false;
            return Task.CompletedTask;
        }

        public void Dispose()
        {
        }
    }
}
