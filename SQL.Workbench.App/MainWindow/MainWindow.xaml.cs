using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using SqlWorkbench.Editor;
using SqlWorkbench.Explorer;

namespace SqlWorkbench;

public partial class MainWindow : Wpf.Ui.Controls.FluentWindow,
    IMainWindowViewActions, IConnectionActions, IConnectionCoordinatorView
{
    private static readonly string AppDataDirectory =
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static readonly string StateFile = Path.Combine(AppDataDirectory, "SqlWorkbench", "workspace.json");
    private readonly QueryHistoryStore queryHistory;
    private readonly QueryRunCommands queryRunCommands;
    private readonly ExecutionPlanCommands executionPlanCommands;
    private readonly EditorResultCommands resultCommands;
    private readonly MainWindowViewModel viewModel;
    private readonly WorkspaceCoordinator workspaceCoordinator;
    private readonly EditorTabCloseCoordinator editorTabCloseCoordinator;
    private readonly ConnectionCoordinator connectionCoordinator;
    private readonly SqlCompletionCoordinator completionCoordinator;
    private readonly EditorZoomCoordinator editorZoomCoordinator;
    private readonly EditorTabFactory editorTabFactory;
    private readonly EditorKeyboardCoordinator editorKeyboardCoordinator;
    private readonly ExplorerFocusCoordinator explorerFocusCoordinator;
    private readonly VimRegisterStore vimRegisterStore = new();

    private readonly EditorTabViewHost editorTabViewHost;
    private readonly bool workspaceInitialized;

    public MainWindow() : this(StateFile)
    {
    }

    internal MainWindow(string workspaceFile)
    {
        workspaceCoordinator = new WorkspaceCoordinator(
            new WorkspaceStore(workspaceFile),
            new WpfWorkspaceConflictInteraction(this));
        queryHistory = new QueryHistoryStore(Path.ChangeExtension(workspaceFile, ".history.json"));
        editorTabViewHost = new EditorTabViewHost(
            () => Tabs,
            CreateEditorTab,
            CloseEditorTabsAsync,
            SaveWorkspaceFromTab);
        editorZoomCoordinator = new EditorZoomCoordinator(WorkspaceSession, editorTabViewHost);
        viewModel = new MainWindowViewModel(this, this, editorTabViewHost,
            new ScriptDocumentService(new WpfWorkbenchInteraction(this)));
        completionCoordinator = new SqlCompletionCoordinator(editorTabViewHost, viewModel.Explorer);
        DataContext = viewModel;
        InitializeComponent();
        explorerFocusCoordinator = new ExplorerFocusCoordinator(DatabaseExplorer, Objects, QueryObjects, Columns, ObjectFilter,
            ObjectVimSearchBar, ObjectVimSearchPrompt, ObjectVimSearchInput, ObjectVimSearchStatus, shortcuts,
            registerStore: vimRegisterStore);
        editorTabCloseCoordinator = new EditorTabCloseCoordinator(
            new WpfEditorTabCloseInteraction(this, viewModel, editor => Tabs.SelectedItem = editor.Tab));
        connectionCoordinator = new ConnectionCoordinator(
            WorkspaceSession,
            new SavedConnectionConnector(new DatabaseConnectionAttempt(new ProviderConnectionTester())),
            new WpfConnectionDialogService(this),
            this);
        viewModel.EditorTabs.Tabs.CollectionChanged += EditorTabsChanged;
        viewModel.EditorTabs.PropertyChanged += ViewModelPropertyChanged;
        var historyRecorder = new QueryHistoryRecorder(queryHistory, message => viewModel.Status = message);
        var queryUi = new WpfQueryExecutionUi(this);
        queryRunCommands = new QueryRunCommands(queryUi, historyRecorder);
        executionPlanCommands = new ExecutionPlanCommands(queryUi);
        resultCommands = new EditorResultCommands(historyRecorder);
        var editorTabActions = new EditorTabActionFactory(
            queryRunCommands, executionPlanCommands, resultCommands, ExportExcelAsync);
        editorTabFactory = new EditorTabFactory(
            WorkspaceSession,
            editorTabViewHost,
            viewModel.EditorTabs,
            editorTabCloseCoordinator,
            editorTabActions,
            editorZoomCoordinator,
            completionCoordinator,
            shortcuts,
            vimRegisterStore);
        editorKeyboardCoordinator = new EditorKeyboardCoordinator(
            viewModel.EditorTabs,
            editorTabViewHost,
            editorTabCloseCoordinator,
            connectionCoordinator,
            completionCoordinator,
            queryRunCommands,
            executionPlanCommands,
            shortcuts,
            explorerFocusCoordinator);
        viewModel.Explorer.PreviewRequested += PreviewExplorerObject;
        viewModel.Explorer.OpenDetailsRequested += ShowObjectDetails;
        RestoreWorkspace();
        RefreshShortcutLabels();
        viewModel.ShowVimMode(WorkspaceSession.VimModeEnabled);
        workspaceInitialized = true;
        UpdateConnectionControls();
        StartIdleConnectionTimer();
    }

    private void StartIdleConnectionTimer()
    {
        var idleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        idleTimer.Tick += async (_, _) => await connectionCoordinator.DisconnectIdleTabsAsync(Stopwatch.GetTimestamp());
        Closed += (_, _) => idleTimer.Stop();
        idleTimer.Start();
    }

    private void WindowClosing(object? sender, CancelEventArgs e)
    {
        if (editorTabCloseCoordinator.IsClosing || OpenEditorTabs.Any(editor => editor.ExecutionState.IsBusy || editor.ExecutionState.HasPendingChanges))
        {
            e.Cancel = true;
            viewModel.Status = "Finish active queries and commit or roll back before closing.";
            return;
        }
        if (!SaveWorkspace(closingWindow: true))
        {
            e.Cancel = true;
            return;
        }
        foreach (EditorTab editor in OpenEditorTabs)
        {
            editor.ExecutionState.Dispose();
        }
    }

    private Task<IReadOnlyList<EditorTabViewModel>> CloseEditorTabsAsync(EditorTab[] editors, EditorTab? keep) =>
        editorTabCloseCoordinator.CloseAsync(editors, keep);

    private void SaveWorkspaceFromTab() => SaveWorkspace();

    private static void OpenWorkspaceMenu(object? target)
    {
        if (target is Wpf.Ui.Controls.Button { ContextMenu: { } menu } button)
        {
            menu.PlacementTarget = button;
            menu.DataContext = button.DataContext;
            menu.IsOpen = true;
        }
    }
}
