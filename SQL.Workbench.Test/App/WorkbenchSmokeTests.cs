using SqlWorkbench.Appearance;
using SqlWorkbench.Connections;
using SqlWorkbench.DatabaseProviders;
using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.Editor;
using SqlWorkbench.Explorer;
using SqlWorkbench.Help;
using SqlWorkbench.Results;
using SqlWorkbench;
using SqlWorkbench.ViewModels;
using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;
using SqlWorkbench.DatabaseProviders.Oracle.QueryExecution.Connections;
using Oracle.ManagedDataAccess.Client;
using CultureInfo = System.Globalization.CultureInfo;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using ICSharpCode.AvalonEdit;
using SqlWorkbench.Workspace;
using Xunit;
using Xunit.Abstractions;
using Button = Wpf.Ui.Controls.Button;

namespace SqlWorkbench.AppTests;

public sealed partial class WorkbenchSmokeTests(ITestOutputHelper output)
{
    private static readonly string[] ExpectedFilteredSheetCells = ["ID", "205"];
    private static readonly string[] ExpectedTnsAliases = ["QA_DB", "STAGING_DB"];

    private static readonly Lazy<Task<Dispatcher>> Ui = new(StartDispatcher);

    [Fact]
    public void ReconnectingKeepsResultsOnlyForTheSameSavedProfile()
    {
        var profile = new Profile("Demo", "localhost", "15219", "FREEPDB1", "WORKBENCH_DEMO", "saved-password");
        var otherProfile = profile with { Username = "OTHER_USER" };
        var database = new TabConnectionState(profile, null);

        Assert.True(database.CanKeepResults(profile));
        Assert.False(database.CanKeepResults(otherProfile));

        database.Connect(new TabConnection(profile, "demo"));
        Assert.False(database.CanKeepResults(profile));
        Assert.Null(database.Profile!.ProtectedPassword);

        database.Disconnect();
        Assert.True(database.CanKeepResults(profile));
        Assert.False(database.CanKeepResults(otherProfile));
    }

    [Fact]
    public Task NewTabButtonAndCloseCommandUseTheIsolatedWorkspace() => RunOnUiAsync(() =>
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.Wpf.");
        try
        {
            string path = Path.Combine(directory.FullName, "workspace.json");
            var window = new MainWindow(path);
            try
            {
                window.Show();
                var tabs = Assert.IsType<TabControl>(window.FindName("Tabs"));
                Assert.Single(tabs.Items);
                var firstTab = Assert.IsType<EditorTab>(Assert.IsType<TabItem>(tabs.SelectedItem).Tag);
                Assert.NotNull(firstTab.Execute.Command);
                Assert.NotNull(firstTab.Explain.Command);
                Assert.NotNull(firstTab.Results.FetchNext.Command);
                Invoke(FindButton(window, "New SQL tab"));
                Application.Current.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                Assert.Equal(2, tabs.Items.Count);

                Assert.IsType<MainWindowViewModel>(window.DataContext).EditorTabs.CloseTabCommand.Execute(null);
                Assert.Single(tabs.Items);
                var stored = new WorkspaceStore(path).Load();
                Assert.Single(stored.Documents!);
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task F1OpensSearchableKeyboardShortcutsAndSavesGridEdits() => RunOnUiAsync(() =>
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.ShortcutHelp.");
        string path = Path.Combine(directory.FullName, "workspace.json");
        var window = new MainWindow(path)
        {
            ShowActivated = false,
            ShowInTaskbar = false,
            Opacity = 0
        };
        try
        {
            window.Show();
            bool opened = false;
            Exception? dialogFailure = null;
            window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                var dialog = window.OwnedWindows.OfType<KeyboardShortcutsWindow>().SingleOrDefault();
                if (dialog == null)
                {
                    return;
                }
                opened = true;
                dialogFailure = Record.Exception(() =>
                {
                    var dialogViewModel = Assert.IsType<KeyboardShortcutsViewModel>(dialog.DataContext);
                    var grid = Assert.IsType<DataGrid>(dialog.FindName("shortcuts"));
                    var filter = Assert.IsType<TextBox>(dialog.FindName("filter"));
                    Assert.True(grid.Items.Count > 10);
                    filter.Text = "Vim";
                    Assert.Equal(7, grid.Items.Count);
                    filter.Text = "Export grid to Excel";
                    Assert.Single(grid.Items);
                    filter.Text = "Find table or view";
                    var findObject = Assert.IsType<ShortcutEntry>(Assert.Single(grid.Items));
                    Assert.Equal("Database explorer", findObject.Area);
                    Assert.Equal("Ctrl+Shift+F", findObject.Keys);
                    filter.Text = "Export grid to Excel";
                    Assert.Contains(dialog.InputBindings.OfType<KeyBinding>(),
                        binding => binding.Key == Key.Escape && ReferenceEquals(binding.Command, ApplicationCommands.Close));
                    grid.Focus();
                    var row = grid.Items[0];
                    grid.SelectedItem = row;
                    grid.CurrentCell = new DataGridCellInfo(row, grid.Columns[1]);
                    grid.UpdateLayout();
                    Assert.True(dialogViewModel.BeginSelectedShortcutEdit());
                    Assert.False(dialogViewModel.ApplyShortcut(new ShortcutKey(Key.F1)));
                    Assert.True(dialogViewModel.ApplyShortcut(new ShortcutKey(Key.F8)));
                    var saveButton = Assert.IsType<Button>(dialog.FindName("saveButton"));
                    Assert.Same(dialogViewModel.SaveCommand, saveButton.Command);
                    saveButton.Command.Execute(saveButton.CommandParameter);
                    Assert.False(dialog.IsVisible);
                });
                if (dialog.IsVisible)
                {
                    dialog.Close();
                }
            }));

            Assert.Contains(window.InputBindings.OfType<KeyBinding>(),
                binding => binding.Key == Key.F1 && ReferenceEquals(binding.Command, ApplicationCommands.Help));
            ApplicationCommands.Help.Execute(null, window);
            Assert.True(opened);
            Assert.Null(dialogFailure);

            Assert.Equal("F8", new WorkspaceStore(path).Load().ShortcutOverrides?["Export"]);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task ExplorerFocusShortcutsFindAndReturnToTheObjectList() => RunOnUiAsync(() =>
    {
        var objects = new ListBox { SelectionMode = SelectionMode.Single };
        objects.Items.Add("EMPLOYEES");
        objects.Items.Add("DEPARTMENT_REPORT");
        var queryObjects = new ListBox { SelectionMode = SelectionMode.Single };
        queryObjects.Items.Add("EMPLOYEES");
        queryObjects.Items.Add("DEPARTMENTS");
        var columnGrid = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, SelectionUnit = DataGridSelectionUnit.Cell };
        columnGrid.Columns.Add(new DataGridTextColumn { Header = "Column" });
        columnGrid.Columns.Add(new DataGridTextColumn { Header = "Type" });
        columnGrid.Items.Add("EMPLOYEE_ID");
        columnGrid.Items.Add("NAME");
        var objectFilter = new TextBox();
        var vimSearchBar = new StackPanel { Visibility = Visibility.Collapsed };
        var vimSearchPrompt = new Label { Content = "/" };
        var vimSearchInput = new TextBox();
        var vimSearchStatus = new TextBlock();
        vimSearchBar.Children.Add(vimSearchPrompt);
        vimSearchBar.Children.Add(vimSearchInput);
        vimSearchBar.Children.Add(vimSearchStatus);
        var explorerLayout = new DockPanel();
        DockPanel.SetDock(objectFilter, Dock.Top);
        DockPanel.SetDock(vimSearchBar, Dock.Bottom);
        explorerLayout.Children.Add(objectFilter);
        explorerLayout.Children.Add(vimSearchBar);
        DockPanel.SetDock(queryObjects, Dock.Bottom);
        explorerLayout.Children.Add(queryObjects);
        DockPanel.SetDock(columnGrid, Dock.Bottom);
        explorerLayout.Children.Add(columnGrid);
        explorerLayout.Children.Add(objects);
        var explorerPane = new System.Windows.Controls.Border { Child = explorerLayout };
        var editor = new EditorTab("select 1", "SQL", 15, new TabConnectionState(null, null));
        editor.Vim.SetEnabled(true);
        var tabs = new TabControl();
        tabs.Items.Add(editor.Tab);
        var layout = new Grid();
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        layout.Children.Add(explorerPane);
        Grid.SetColumn(tabs, 1);
        layout.Children.Add(tabs);
        var window = new Window { Content = layout, Width = 1000, Height = 600, ShowInTaskbar = false, Opacity = 0 };
        var shortcuts = new WorkbenchShortcuts();
        var coordinator = new ExplorerFocusCoordinator(explorerPane, objects, queryObjects, columnGrid, objectFilter,
            vimSearchBar, vimSearchPrompt, vimSearchInput, vimSearchStatus, shortcuts);
        bool WindowCommand(Key key, ModifierKeys modifiers = ModifierKeys.None) =>
            coordinator.HandleWindowCommand(editor, editor.Sql.IsKeyboardFocusWithin, key, modifiers);

        try
        {
            window.Show();
            window.UpdateLayout();
            Assert.True(editor.Sql.TextArea.Focus());
            double explorerWidthFromEditor = layout.ColumnDefinitions[0].ActualWidth;
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.OemPeriod, ModifierKeys.Shift));
            window.UpdateLayout();
            Assert.True(layout.ColumnDefinitions[0].ActualWidth < explorerWidthFromEditor);
            double narrowerExplorerWidth = layout.ColumnDefinitions[0].ActualWidth;
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.OemComma, ModifierKeys.Shift));
            window.UpdateLayout();
            Assert.True(layout.ColumnDefinitions[0].ActualWidth > narrowerExplorerWidth);
            Assert.True(editor.Vim.HandleKey(Key.D1, ModifierKeys.None));
            Assert.True(editor.Vim.HandleKey(Key.D0, ModifierKeys.None));
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.OemPeriod, ModifierKeys.Shift));
            window.UpdateLayout();
            Assert.True(layout.ColumnDefinitions[0].ActualWidth <= explorerWidthFromEditor - 90);
            layout.ColumnDefinitions[0].Width = new GridLength(260);
            window.UpdateLayout();

            Assert.True(coordinator.HandleWindowCommand(editor, editorFocused: true, Key.W, ModifierKeys.Control));
            Assert.True(coordinator.HandleWindowCommand(editor, editorFocused: true, Key.Left, ModifierKeys.None));

            Assert.True(coordinator.IsFocused);
            Assert.True(objects.IsKeyboardFocusWithin);
            Assert.True(coordinator.HandleShortcut(Key.F, ModifierKeys.Control | ModifierKeys.Shift));
            Assert.True(objectFilter.IsKeyboardFocusWithin);

            Assert.True(coordinator.HandleShortcut(Key.Enter, ModifierKeys.None));
            Assert.True(objects.IsKeyboardFocusWithin);
            Assert.Equal(0, objects.SelectedIndex);

            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.J));
            Assert.True(queryObjects.IsKeyboardFocusWithin);
            Assert.True(WindowCommand(Key.J));
            Assert.Equal(1, queryObjects.SelectedIndex);
            Assert.True(WindowCommand(Key.Y));
            Assert.True(WindowCommand(Key.Y));
            Assert.Equal("DEPARTMENTS", coordinator.RegisterText);
            Assert.True(WindowCommand(Key.OemQuestion));
            Assert.True(vimSearchInput.IsKeyboardFocusWithin);
            vimSearchInput.Text = "EMP";
            Assert.True(coordinator.HandleShortcut(Key.Enter, ModifierKeys.None));
            Assert.Equal(0, queryObjects.SelectedIndex);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.K));
            Assert.True(objects.IsKeyboardFocusWithin);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.J));
            Assert.True(queryObjects.IsKeyboardFocusWithin);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.J));
            Assert.True(columnGrid.IsKeyboardFocusWithin);
            Assert.Same(columnGrid.Items[0], columnGrid.CurrentCell.Item);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.K));
            Assert.True(queryObjects.IsKeyboardFocusWithin);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.J));
            Assert.True(columnGrid.IsKeyboardFocusWithin);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.Right));
            Assert.True(editor.Sql.IsKeyboardFocusWithin);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.Left));
            Assert.True(columnGrid.IsKeyboardFocusWithin);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.K));
            Assert.True(queryObjects.IsKeyboardFocusWithin);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.Right));
            Assert.True(editor.Sql.IsKeyboardFocusWithin);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.Left));
            Assert.True(queryObjects.IsKeyboardFocusWithin);

            double explorerWidth = layout.ColumnDefinitions[0].ActualWidth;
            Assert.True(WindowCommand(Key.D1));
            Assert.True(WindowCommand(Key.D0));
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.OemPeriod, ModifierKeys.Shift));
            window.UpdateLayout();
            Assert.True(layout.ColumnDefinitions[0].ActualWidth >= explorerWidth + 90);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.OemPlus));
            window.UpdateLayout();
            double equalExplorerWidth = layout.ColumnDefinitions[0].ActualWidth;
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.Oem5, ModifierKeys.Shift));
            window.UpdateLayout();
            Assert.True(layout.ColumnDefinitions[0].ActualWidth > equalExplorerWidth);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.OemPlus));
            layout.ColumnDefinitions[0].Width = new GridLength(260);
            window.UpdateLayout();
            explorerWidth = layout.ColumnDefinitions[0].ActualWidth;
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.D1));
            Assert.True(WindowCommand(Key.D0));
            Assert.True(WindowCommand(Key.OemPeriod, ModifierKeys.Shift));
            window.UpdateLayout();
            Assert.True(layout.ColumnDefinitions[0].ActualWidth >= explorerWidth + 90);
            layout.ColumnDefinitions[0].Width = new GridLength(260);
            window.UpdateLayout();

            Assert.True(coordinator.HandleShortcut(Key.F, ModifierKeys.Control | ModifierKeys.Shift));
            Assert.True(coordinator.HandleShortcut(Key.Escape, ModifierKeys.None));
            Assert.True(objects.IsKeyboardFocusWithin);

            Assert.True(coordinator.HandleWindowCommand(editor, editorFocused: false, Key.W, ModifierKeys.Control));
            Assert.True(coordinator.HandleWindowCommand(editor, editorFocused: false, Key.Right, ModifierKeys.None));
            Assert.True(editor.Sql.IsKeyboardFocusWithin);

            using var rows = new DataTable();
            rows.Columns.Add("ID", typeof(int));
            rows.Columns.Add("NOTE", typeof(string));
            rows.Rows.Add(1, "first");
            rows.Rows.Add(2, "second");
            editor.Results.ShowQueryResult(new QueryResult(rows, false, null), "select 1");
            window.UpdateLayout();
            var resultGrid = Assert.IsType<DataGrid>(editor.Results.FindName("grid"));
            var diffGrid = Assert.IsType<DataGrid>(editor.Results.FindName("diffDetailsGrid"));
            var explorerColumn = layout.ColumnDefinitions[0];
            Assert.False(editor.Results.HasVisibleDiffDetails);
            editor.Results.FocusResultGrid();
            double explorerWidthWithoutDiff = explorerColumn.ActualWidth;
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.D3));
            Assert.True(WindowCommand(Key.OemPeriod, ModifierKeys.Shift));
            window.UpdateLayout();
            Assert.Equal(explorerWidthWithoutDiff, explorerColumn.ActualWidth);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.D2));
            Assert.True(WindowCommand(Key.OemComma, ModifierKeys.Shift));
            window.UpdateLayout();
            Assert.Equal(explorerWidthWithoutDiff, explorerColumn.ActualWidth);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.Oem5, ModifierKeys.Shift));
            window.UpdateLayout();
            Assert.Equal(explorerWidthWithoutDiff, explorerColumn.ActualWidth);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.OemPlus));
            window.UpdateLayout();
            Assert.Equal(explorerWidthWithoutDiff, explorerColumn.ActualWidth);
            Assert.IsType<CheckBox>(editor.Results.FindName("diffModeToggle")).IsChecked = true;
            window.UpdateLayout();
            editor.Results.FocusResultGrid();
            Assert.True(editor.Results.HasVimFocus);
            var compareColumn = Assert.IsType<ColumnDefinition>(editor.Results.FindName("diffDetailsColumn"));
            double compareWidth = compareColumn.ActualWidth;
            Assert.True(WindowCommand(Key.D1));
            Assert.True(WindowCommand(Key.D0));
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.OemPeriod, ModifierKeys.Shift));
            window.UpdateLayout();
            Assert.True(compareColumn.ActualWidth < compareWidth);
            compareWidth = compareColumn.ActualWidth;
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.D2));
            Assert.True(WindowCommand(Key.OemPeriod, ModifierKeys.Shift));
            window.UpdateLayout();
            Assert.True(compareColumn.ActualWidth < compareWidth);
            compareWidth = compareColumn.ActualWidth;
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.Equal('<', VimEditorMode.ReadCommand(Key.OemComma, shift: true));
            Assert.True(WindowCommand(Key.OemComma, ModifierKeys.Shift));
            window.UpdateLayout();
            Assert.True(compareColumn.ActualWidth > compareWidth);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.Oem5, ModifierKeys.Shift));
            window.UpdateLayout();
            Assert.True(compareColumn.ActualWidth <= 268);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.OemPlus));
            window.UpdateLayout();
            var resultColumn = Assert.IsType<ColumnDefinition>(editor.Results.FindName("resultGridColumn"));
            Assert.InRange(Math.Abs(resultColumn.ActualWidth - compareColumn.ActualWidth), 0, 1);

            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.Right));
            Assert.True(editor.Results.HasDiffDetailsFocus);
            compareWidth = compareColumn.ActualWidth;
            Assert.True(WindowCommand(Key.D3));
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.OemPeriod, ModifierKeys.Shift));
            window.UpdateLayout();
            Assert.True(compareColumn.ActualWidth >= compareWidth + 20);
            compareWidth = compareColumn.ActualWidth;
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.D2));
            Assert.True(WindowCommand(Key.OemComma, ModifierKeys.Shift));
            window.UpdateLayout();
            Assert.True(compareColumn.ActualWidth < compareWidth);
            compareWidth = compareColumn.ActualWidth;
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.OemComma, ModifierKeys.Shift));
            window.UpdateLayout();
            Assert.True(compareColumn.ActualWidth < compareWidth);
            compareWidth = compareColumn.ActualWidth;
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.Oem5, ModifierKeys.Shift));
            window.UpdateLayout();
            Assert.True(compareColumn.ActualWidth > compareWidth + 100);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.OemPlus));
            window.UpdateLayout();
            Assert.InRange(Math.Abs(resultColumn.ActualWidth - compareColumn.ActualWidth), 0, 1);

            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.Up));
            Assert.True(editor.Sql.IsKeyboardFocusWithin);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.Down));
            Assert.True(editor.Results.HasDiffDetailsFocus);

            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.Left));
            Assert.True(resultGrid.IsKeyboardFocusWithin);
            Assert.False(editor.Results.HasDiffDetailsFocus);

            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.Up));
            Assert.True(editor.Sql.IsKeyboardFocusWithin);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.Down));
            Assert.True(resultGrid.IsKeyboardFocusWithin);

            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.Right));
            Assert.True(diffGrid.IsKeyboardFocusWithin);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.Left));
            Assert.True(resultGrid.IsKeyboardFocusWithin);

            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.Left));
            Assert.True(objects.IsKeyboardFocusWithin);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.J));
            Assert.True(queryObjects.IsKeyboardFocusWithin);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.J));
            Assert.True(columnGrid.IsKeyboardFocusWithin);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.Right));
            Assert.True(resultGrid.IsKeyboardFocusWithin);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.Left));
            Assert.True(columnGrid.IsKeyboardFocusWithin);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.K));
            Assert.True(queryObjects.IsKeyboardFocusWithin);
            Assert.True(WindowCommand(Key.W, ModifierKeys.Control));
            Assert.True(WindowCommand(Key.Right));
            Assert.True(resultGrid.IsKeyboardFocusWithin);
        }
        finally
        {
            window.Close();
            editor.ExecutionState.Dispose();
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task ExplorerObjectListSupportsVimNavigationSearchAndJumps() => RunOnUiAsync(() =>
    {
        var objects = new ListBox { SelectionMode = SelectionMode.Single };
        var queryObjects = new ListBox { SelectionMode = SelectionMode.Single };
        foreach (string name in new[]
        {
            "ALPHA", "BETA", "DELTA", "GAMMA", "OMEGA", "THETA", "IOTA", "KAPPA", "LAMBDA", "MU", "NU", "OMICRON"
        })
        {
            objects.Items.Add(name);
        }
        var objectFilter = new TextBox();
        var vimSearchBar = new StackPanel { Visibility = Visibility.Collapsed };
        var vimSearchPrompt = new Label { Content = "/" };
        var vimSearchInput = new TextBox();
        var vimSearchStatus = new TextBlock();
        vimSearchBar.Children.Add(vimSearchPrompt);
        vimSearchBar.Children.Add(vimSearchInput);
        vimSearchBar.Children.Add(vimSearchStatus);
        var explorerLayout = new DockPanel();
        DockPanel.SetDock(objectFilter, Dock.Top);
        DockPanel.SetDock(vimSearchBar, Dock.Bottom);
        explorerLayout.Children.Add(objectFilter);
        explorerLayout.Children.Add(vimSearchBar);
        DockPanel.SetDock(queryObjects, Dock.Bottom);
        explorerLayout.Children.Add(queryObjects);
        explorerLayout.Children.Add(objects);
        var explorerPane = new System.Windows.Controls.Border { Child = explorerLayout };
        var editor = new EditorTab("select 1", "SQL", 15, new TabConnectionState(null, null));
        editor.Vim.SetEnabled(true);
        var window = new Window
        {
            Content = explorerPane,
            Width = 400,
            Height = 360,
            ShowInTaskbar = false,
            Opacity = 0
        };
        var coordinator = new ExplorerFocusCoordinator(explorerPane, objects, queryObjects, new DataGrid(), objectFilter,
            vimSearchBar, vimSearchPrompt, vimSearchInput, vimSearchStatus, new WorkbenchShortcuts());

        bool KeyDown(Key key, ModifierKeys modifiers = ModifierKeys.None) =>
            coordinator.HandleWindowCommand(editor, editorFocused: false, key, modifiers);
        void TextInput(string text)
        {
            var composition = new TextComposition(InputManager.Current, objects, text);
            objects.RaiseEvent(new TextCompositionEventArgs(InputManager.Current.PrimaryKeyboardDevice, composition)
            {
                RoutedEvent = TextCompositionManager.PreviewTextInputEvent
            });
        }

        try
        {
            window.Show();
            window.UpdateLayout();
            coordinator.FocusObjects(() => { });

            Assert.True(KeyDown(Key.D3));
            Assert.True(KeyDown(Key.J));
            Assert.Equal(3, objects.SelectedIndex);
            Assert.True(KeyDown(Key.K));
            Assert.Equal(2, objects.SelectedIndex);
            Assert.True(KeyDown(Key.W));
            Assert.Equal(3, objects.SelectedIndex);
            Assert.True(KeyDown(Key.B));
            Assert.Equal(2, objects.SelectedIndex);
            Assert.True(KeyDown(Key.L));
            Assert.Equal(2, objects.SelectedIndex);
            Assert.True(KeyDown(Key.Left));
            Assert.Equal(2, objects.SelectedIndex);
            Assert.True(KeyDown(Key.D4, ModifierKeys.Shift));
            Assert.Equal(2, objects.SelectedIndex);
            Assert.True(KeyDown(Key.D6, ModifierKeys.Shift));
            Assert.Equal(2, objects.SelectedIndex);
            Assert.True(KeyDown(Key.Down));
            Assert.Equal(3, objects.SelectedIndex);
            Assert.True(KeyDown(Key.Up));
            Assert.Equal(2, objects.SelectedIndex);
            Assert.True(KeyDown(Key.Home));
            Assert.Equal(0, objects.SelectedIndex);
            Assert.True(KeyDown(Key.End));
            Assert.Equal(objects.Items.Count - 1, objects.SelectedIndex);
            Assert.True(KeyDown(Key.Home));
            Assert.True(KeyDown(Key.PageDown));
            Assert.True(objects.SelectedIndex > 0);
            Assert.True(KeyDown(Key.PageUp));
            Assert.Equal(0, objects.SelectedIndex);
            Assert.True(KeyDown(Key.F, ModifierKeys.Control));
            Assert.Equal(objects.Items.Count - 1, objects.SelectedIndex);
            Assert.True(KeyDown(Key.B, ModifierKeys.Control));
            Assert.Equal(0, objects.SelectedIndex);
            Assert.True(KeyDown(Key.D, ModifierKeys.Control));
            Assert.True(objects.SelectedIndex > 0);
            Assert.True(KeyDown(Key.U, ModifierKeys.Control));
            Assert.Equal(0, objects.SelectedIndex);

            Assert.True(KeyDown(Key.G));
            Assert.True(KeyDown(Key.G));
            Assert.Equal(0, objects.SelectedIndex);
            Assert.True(KeyDown(Key.D5));
            Assert.True(KeyDown(Key.D0));
            Assert.True(KeyDown(Key.D5, ModifierKeys.Shift));
            Assert.Equal(5, objects.SelectedIndex);
            Assert.True(KeyDown(Key.G, ModifierKeys.Shift));
            Assert.Equal(objects.Items.Count - 1, objects.SelectedIndex);
            Assert.True(KeyDown(Key.D2));
            Assert.True(KeyDown(Key.G, ModifierKeys.Shift));
            Assert.Equal(1, objects.SelectedIndex);

            Assert.True(KeyDown(Key.OemQuestion));
            Assert.True(vimSearchInput.IsKeyboardFocusWithin);
            Assert.Equal(Visibility.Visible, vimSearchBar.Visibility);
            Assert.Equal("", objectFilter.Text);
            Assert.Equal(12, objects.Items.Count);
            vimSearchInput.Text = "TA";
            Assert.Equal(1, objects.SelectedIndex);
            Assert.True(coordinator.HandleShortcut(Key.Enter, ModifierKeys.None));
            Assert.Equal(2, objects.SelectedIndex);
            Assert.Equal("", objectFilter.Text);
            Assert.Equal(12, objects.Items.Count);
            Assert.True(KeyDown(Key.D2));
            Assert.True(KeyDown(Key.N));
            Assert.Equal(6, objects.SelectedIndex);
            Assert.True(KeyDown(Key.N, ModifierKeys.Shift));
            Assert.Equal(5, objects.SelectedIndex);

            Assert.True(KeyDown(Key.OemQuestion));
            vimSearchInput.Text = "GAMMA";
            Assert.True(coordinator.HandleShortcut(Key.Enter, ModifierKeys.None));
            Assert.Equal(3, objects.SelectedIndex);
            Assert.True(KeyDown(Key.O, ModifierKeys.Control));
            Assert.Equal(5, objects.SelectedIndex);
            Assert.Equal("", objectFilter.Text);
            Assert.True(KeyDown(Key.I, ModifierKeys.Control));
            Assert.Equal("", objectFilter.Text);
            Assert.Equal(3, objects.SelectedIndex);
            Assert.True(KeyDown(Key.N));
            Assert.Equal(3, objects.SelectedIndex);
            Assert.True(KeyDown(Key.N, ModifierKeys.Shift));
            Assert.Equal(3, objects.SelectedIndex);

            Assert.True(KeyDown(Key.OemQuestion, ModifierKeys.Shift));
            Assert.Equal("?", vimSearchPrompt.Content);
            vimSearchInput.Text = "DELTA";
            Assert.True(coordinator.HandleShortcut(Key.Enter, ModifierKeys.None));
            Assert.Equal(2, objects.SelectedIndex);
            Assert.Equal("", objectFilter.Text);

            Assert.True(KeyDown(Key.OemQuestion));
            vimSearchInput.Text = "NO_MATCH";
            Assert.True(coordinator.HandleShortcut(Key.Enter, ModifierKeys.None));
            Assert.True(vimSearchInput.IsKeyboardFocusWithin);
            Assert.Equal("No matching objects.", vimSearchStatus.Text);
            Assert.Equal(12, objects.Items.Count);
            Assert.True(coordinator.HandleShortcut(Key.Escape, ModifierKeys.None));
            Assert.True(objects.IsKeyboardFocusWithin);
            Assert.Equal(2, objects.SelectedIndex);

            Assert.True(KeyDown(Key.F));
            TextInput("O");
            Assert.Equal(4, objects.SelectedIndex);
            Assert.True(KeyDown(Key.F, ModifierKeys.Shift));
            TextInput("A");
            Assert.Equal(3, objects.SelectedIndex);
            Assert.True(KeyDown(Key.T));
            TextInput("T");
            Assert.Equal(4, objects.SelectedIndex);
            Assert.True(KeyDown(Key.T, ModifierKeys.Shift));
            TextInput("E");
            Assert.Equal(3, objects.SelectedIndex);
        }
        finally
        {
            window.Close();
            editor.ExecutionState.Dispose();
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task ExplorerListSupportsVimYanksVisualBlockAndClipboardRegister() => RunOnUiAsync(() =>
    {
        var objects = new ListBox { SelectionMode = SelectionMode.Single };
        var queryObjects = new ListBox { SelectionMode = SelectionMode.Single };
        objects.Items.Add("ALPHA BETA");
        objects.Items.Add("GAMMA DELTA");
        objects.Items.Add("OMEGA THETA");
        var objectFilter = new TextBox();
        var vimSearchBar = new StackPanel { Visibility = Visibility.Collapsed };
        var vimSearchPrompt = new Label { Content = "/" };
        var vimSearchInput = new TextBox();
        var vimSearchStatus = new TextBlock();
        vimSearchBar.Children.Add(vimSearchPrompt);
        vimSearchBar.Children.Add(vimSearchInput);
        vimSearchBar.Children.Add(vimSearchStatus);
        var explorerLayout = new DockPanel();
        DockPanel.SetDock(objectFilter, Dock.Top);
        DockPanel.SetDock(vimSearchBar, Dock.Bottom);
        explorerLayout.Children.Add(objectFilter);
        explorerLayout.Children.Add(vimSearchBar);
        DockPanel.SetDock(queryObjects, Dock.Bottom);
        explorerLayout.Children.Add(queryObjects);
        explorerLayout.Children.Add(objects);
        var explorerPane = new System.Windows.Controls.Border { Child = explorerLayout };
        var registerStore = new VimRegisterStore();
        var editor = new EditorTab("select 1", "SQL", 15, new TabConnectionState(null, null), registerStore);
        editor.Vim.SetEnabled(true);
        var window = new Window { Content = explorerPane, Width = 400, Height = 300, ShowInTaskbar = false, Opacity = 0 };
        string? clipboard = null;
        var coordinator = new ExplorerFocusCoordinator(explorerPane, objects, queryObjects, new DataGrid(), objectFilter,
            vimSearchBar, vimSearchPrompt, vimSearchInput, vimSearchStatus, new WorkbenchShortcuts(),
            text => { clipboard = text; return true; }, registerStore);

        bool KeyDown(Key key, ModifierKeys modifiers = ModifierKeys.None) =>
            coordinator.HandleWindowCommand(editor, editorFocused: false, key, modifiers);
        void ClipboardRegister() =>
            Assert.True(KeyDown(Key.OemQuotes, ModifierKeys.Shift) && KeyDown(Key.OemPlus, ModifierKeys.Shift));
        void TextInput(string text)
        {
            var composition = new TextComposition(InputManager.Current, objects, text);
            objects.RaiseEvent(new TextCompositionEventArgs(InputManager.Current.PrimaryKeyboardDevice, composition)
            {
                RoutedEvent = TextCompositionManager.PreviewTextInputEvent
            });
        }

        try
        {
            window.Show();
            window.UpdateLayout();
            coordinator.FocusObjects(() => { });

            ClipboardRegister();
            Assert.True(KeyDown(Key.Y));
            Assert.True(KeyDown(Key.I));
            Assert.True(KeyDown(Key.W));
            Assert.Equal("ALPHA", clipboard);

            ClipboardRegister();
            Assert.True(KeyDown(Key.Y));
            Assert.True(KeyDown(Key.A));
            Assert.True(KeyDown(Key.W));
            Assert.Equal("ALPHA ", clipboard);

            ClipboardRegister();
            Assert.True(KeyDown(Key.Y));
            Assert.True(KeyDown(Key.F));
            TextInput("B");
            Assert.Equal("ALPHA B", clipboard);

            Assert.True(KeyDown(Key.Y));
            Assert.True(KeyDown(Key.Y));
            Assert.Equal("ALPHA BETA", coordinator.RegisterText);
            Assert.Equal("ALPHA B", clipboard);

            Assert.True(editor.Vim.HandleKey(Key.P, ModifierKeys.None));
            Assert.Contains("ALPHA BETA", editor.Sql.Text);
            editor.Sql.CaretOffset = 0;
            Assert.True(editor.Vim.HandleKey(Key.Y, ModifierKeys.None));
            Assert.True(editor.Vim.HandleKey(Key.Y, ModifierKeys.None));
            Assert.Equal("select 1", coordinator.RegisterText);

            ClipboardRegister();
            Assert.True(KeyDown(Key.Y));
            Assert.True(KeyDown(Key.Y));
            Assert.Equal("ALPHA BETA", clipboard);

            Assert.True(KeyDown(Key.V, ModifierKeys.Control));
            Assert.True(KeyDown(Key.J));
            Assert.Single(objects.SelectedItems);
            ClipboardRegister();
            Assert.True(KeyDown(Key.Y));
            Assert.Equal("GAMMA DELTA", clipboard);
            Assert.Single(objects.SelectedItems);

            Assert.True(KeyDown(Key.V, ModifierKeys.Control));
            Assert.True(KeyDown(Key.J));
            Assert.Single(objects.SelectedItems);
            Assert.True(KeyDown(Key.C, ModifierKeys.Control));
            Assert.Single(objects.SelectedItems);
            Assert.Equal("GAMMA DELTA", clipboard);
        }
        finally
        {
            window.Close();
            editor.ExecutionState.Dispose();
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task ExplorerColumnGridUsesSharedVimGridCommands() => RunOnUiAsync(() =>
    {
        var objects = new ListBox { SelectionMode = SelectionMode.Single };
        objects.Items.Add("EMPLOYEES");
        var queryObjects = new ListBox { SelectionMode = SelectionMode.Single };
        queryObjects.Items.Add("HR.EMPLOYEES");
        var columns = new DataGrid
        {
            AutoGenerateColumns = false,
            IsReadOnly = true,
            SelectionUnit = DataGridSelectionUnit.Cell
        };
        columns.Columns.Add(new DataGridTextColumn { Header = "Column", SortMemberPath = nameof(ColumnInfo.Name) });
        columns.Columns.Add(new DataGridTextColumn { Header = "Type", SortMemberPath = nameof(ColumnInfo.Type) });
        columns.Items.Add(new ColumnInfo("EMPLOYEE_ID", "NUMBER", "N", null, 8, 0, null));
        columns.Items.Add(new ColumnInfo("EMPLOYEE_NAME", "VARCHAR2", "Y", 100, null, null, null));

        var objectFilter = new TextBox();
        var vimSearchBar = new StackPanel { Visibility = Visibility.Collapsed };
        var vimSearchPrompt = new Label { Content = "/" };
        var vimSearchInput = new TextBox();
        var vimSearchStatus = new TextBlock();
        vimSearchBar.Children.Add(vimSearchPrompt);
        vimSearchBar.Children.Add(vimSearchInput);
        vimSearchBar.Children.Add(vimSearchStatus);
        var explorerLayout = new DockPanel();
        DockPanel.SetDock(objectFilter, Dock.Top);
        explorerLayout.Children.Add(objectFilter);
        DockPanel.SetDock(vimSearchBar, Dock.Bottom);
        explorerLayout.Children.Add(vimSearchBar);
        DockPanel.SetDock(queryObjects, Dock.Bottom);
        explorerLayout.Children.Add(queryObjects);
        DockPanel.SetDock(columns, Dock.Bottom);
        explorerLayout.Children.Add(columns);
        explorerLayout.Children.Add(objects);
        var explorerPane = new System.Windows.Controls.Border { Child = explorerLayout };
        string? clipboard = null;
        var registerStore = new VimRegisterStore();
        var editor = new EditorTab("select 1", "SQL", 15, new TabConnectionState(null, null), registerStore);
        editor.Vim.SetEnabled(true);
        var window = new Window { Content = explorerPane, Width = 500, Height = 400, ShowInTaskbar = false, Opacity = 0 };
        var coordinator = new ExplorerFocusCoordinator(explorerPane, objects, queryObjects, columns, objectFilter,
            vimSearchBar, vimSearchPrompt, vimSearchInput, vimSearchStatus, new WorkbenchShortcuts(),
            text => { clipboard = text; return true; }, registerStore);

        bool KeyDown(Key key, ModifierKeys modifiers = ModifierKeys.None) =>
            coordinator.HandleWindowCommand(editor, editorFocused: false, key, modifiers);

        try
        {
            window.Show();
            window.UpdateLayout();
            coordinator.FocusObjects(() => { });
            Assert.True(KeyDown(Key.W, ModifierKeys.Control));
            Assert.True(KeyDown(Key.J));
            Assert.True(KeyDown(Key.W, ModifierKeys.Control));
            Assert.True(KeyDown(Key.J));
            Assert.True(columns.IsKeyboardFocusWithin);

            Assert.True(KeyDown(Key.J));
            Assert.Same(columns.Items[1], columns.CurrentCell.Item);
            Assert.True(KeyDown(Key.L));
            Assert.Same(columns.Columns[1], columns.CurrentCell.Column);
            Assert.True(KeyDown(Key.K));
            Assert.Same(columns.Items[0], columns.CurrentCell.Item);
            Assert.True(KeyDown(Key.G));
            Assert.True(KeyDown(Key.G));
            Assert.Same(columns.Items[0], columns.CurrentCell.Item);

            Assert.True(KeyDown(Key.OemQuestion));
            Assert.True(vimSearchInput.IsKeyboardFocusWithin);
            vimSearchInput.Text = "EMPLOYEE_NAME";
            Assert.True(coordinator.HandleShortcut(Key.Enter, ModifierKeys.None));
            Assert.Same(columns.Items[1], columns.CurrentCell.Item);
            Assert.Same(columns.Columns[0], columns.CurrentCell.Column);

            Assert.True(KeyDown(Key.Y));
            Assert.True(KeyDown(Key.I));
            Assert.True(KeyDown(Key.W));
            Assert.Equal("EMPLOYEE_NAME", coordinator.RegisterText);
            Assert.True(KeyDown(Key.Y));
            Assert.True(KeyDown(Key.Y));
            Assert.Equal("EMPLOYEE_NAME\tVARCHAR2", coordinator.RegisterText);
            Assert.True(editor.Vim.HandleKey(Key.P, ModifierKeys.None));
            Assert.Contains("EMPLOYEE_NAME\tVARCHAR2", editor.Sql.Text);
            Assert.True(KeyDown(Key.OemQuotes, ModifierKeys.Shift));
            Assert.True(KeyDown(Key.OemPlus, ModifierKeys.Shift));
            Assert.True(KeyDown(Key.Y));
            Assert.True(KeyDown(Key.Y));
            Assert.Equal("EMPLOYEE_NAME\tVARCHAR2", clipboard);

            Assert.True(KeyDown(Key.V, ModifierKeys.Control));
            Assert.True(KeyDown(Key.K));
            Assert.True(KeyDown(Key.L));
            Assert.True(KeyDown(Key.Y));
            Assert.Equal("EMPLOYEE_ID\tNUMBER" + Environment.NewLine + "EMPLOYEE_NAME\tVARCHAR2",
                coordinator.RegisterText);
        }
        finally
        {
            window.Close();
            editor.ExecutionState.Dispose();
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task ResultGridSupportsVimYanksVisualBlockAndClipboardRegister() => RunOnUiAsync(() =>
    {
        using var execution = new EditorExecutionState();
        string? clipboard = null;
        var registerStore = new VimRegisterStore();
        var pane = new QueryResultsPane(execution, text => { clipboard = text; return true; }, registerStore);
        var editor = new TextEditor { Text = "SELECT 1" };
        var vim = new VimEditorMode(editor, _ => { }, registerStore: registerStore);
        vim.SetEnabled(true);
        var window = new Window { Content = pane, Width = 800, Height = 400, ShowInTaskbar = false, Opacity = 0 };
        using var rows = new DataTable();
        rows.Columns.Add("NAME", typeof(string));
        rows.Columns.Add("ID", typeof(int));
        rows.Rows.Add("ALPHA BETA", 1);
        rows.Rows.Add("GAMMA DELTA", 2);

        bool KeyDown(Key key, ModifierKeys modifiers = ModifierKeys.None) => pane.HandleVimKey(key, modifiers);
        void ClipboardRegister() =>
            Assert.True(KeyDown(Key.OemQuotes, ModifierKeys.Shift) && KeyDown(Key.OemPlus, ModifierKeys.Shift));
        void TextInput(string text)
        {
            var grid = Assert.IsType<DataGrid>(pane.FindName("grid"));
            var composition = new TextComposition(InputManager.Current, grid, text);
            grid.RaiseEvent(new TextCompositionEventArgs(InputManager.Current.PrimaryKeyboardDevice, composition)
            {
                RoutedEvent = TextCompositionManager.PreviewTextInputEvent
            });
        }

        try
        {
            window.Show();
            pane.ShowQueryResult(new QueryResult(rows, false, null), "select");
            window.UpdateLayout();
            pane.FocusVimGrid();

            ClipboardRegister();
            Assert.True(KeyDown(Key.Y));
            Assert.True(KeyDown(Key.I));
            Assert.True(KeyDown(Key.W));
            Assert.Equal("ALPHA", clipboard);

            ClipboardRegister();
            Assert.True(KeyDown(Key.Y));
            Assert.True(KeyDown(Key.A));
            Assert.True(KeyDown(Key.W));
            Assert.Equal("ALPHA ", clipboard);

            ClipboardRegister();
            Assert.True(KeyDown(Key.Y));
            Assert.True(KeyDown(Key.F));
            TextInput("B");
            Assert.Equal("ALPHA B", clipboard);

            Assert.True(KeyDown(Key.Y));
            Assert.True(KeyDown(Key.Y));
            Assert.Equal("ALPHA BETA\t1", pane.VimRegisterText);
            Assert.Equal("ALPHA B", clipboard);

            Assert.True(vim.HandleKey(Key.P, ModifierKeys.None));
            Assert.Contains("ALPHA BETA\t1", editor.Text);
            editor.CaretOffset = 0;
            Assert.True(vim.HandleKey(Key.Y, ModifierKeys.None));
            Assert.True(vim.HandleKey(Key.Y, ModifierKeys.None));
            Assert.Equal("SELECT 1", pane.VimRegisterText);

            ClipboardRegister();
            Assert.True(KeyDown(Key.Y));
            Assert.True(KeyDown(Key.Y));
            Assert.Equal("ALPHA BETA\t1", clipboard);

            Assert.True(KeyDown(Key.V, ModifierKeys.Control));
            Assert.True(KeyDown(Key.J));
            Assert.True(KeyDown(Key.L));
            var grid = Assert.IsType<DataGrid>(pane.FindName("grid"));
            Assert.Equal(4, grid.SelectedCells.Count);
            ClipboardRegister();
            Assert.True(KeyDown(Key.Y));
            Assert.Equal($"ALPHA BETA\t1{Environment.NewLine}GAMMA DELTA\t2", clipboard);
            Assert.Single(grid.SelectedCells);

            Assert.True(KeyDown(Key.V, ModifierKeys.Control));
            Assert.True(KeyDown(Key.H));
            Assert.True(KeyDown(Key.C, ModifierKeys.Control));
            Assert.Single(grid.SelectedCells);
            Assert.Equal($"ALPHA BETA\t1{Environment.NewLine}GAMMA DELTA\t2", clipboard);

            editor.Text = "SELECT 1";
            editor.CaretOffset = editor.Text.Length;
            Assert.True(vim.HandleKey(Key.P, ModifierKeys.None));
            string[] pastedLines = editor.Text.Split([Environment.NewLine], StringSplitOptions.None);
            Assert.Equal(2, pastedLines.Length);
            Assert.Equal("SELECT 1ALPHA BETA\t1", pastedLines[0]);
            Assert.Equal("        GAMMA DELTA\t2", pastedLines[1]);
            Assert.True(vim.HandleKey(Key.U, ModifierKeys.None));
            Assert.Equal("SELECT 1", editor.Text);
        }
        finally
        {
            window.Close();
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task ResultGridsShowThemeColoredColumnSeparators() => RunOnUiAsync(() =>
    {
        using var execution = new EditorExecutionState();
        var pane = new QueryResultsPane(execution);
        var window = new Window { Content = pane, Width = 800, Height = 400, ShowInTaskbar = false, Opacity = 0 };
        try
        {
            window.Show();
            window.UpdateLayout();
            var resultGrid = Assert.IsType<DataGrid>(pane.FindName("grid"));
            var diffGrid = Assert.IsType<DataGrid>(pane.FindName("diffDetailsGrid"));
            var gridLineBrush = Application.Current.Resources["WorkbenchGridLine"];

            Assert.Equal(DataGridGridLinesVisibility.All, resultGrid.GridLinesVisibility);
            Assert.Equal(gridLineBrush, resultGrid.VerticalGridLinesBrush);
            Assert.Equal(DataGridGridLinesVisibility.All, diffGrid.GridLinesVisibility);
            Assert.Equal(gridLineBrush, diffGrid.VerticalGridLinesBrush);
        }
        finally
        {
            window.Close();
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task LargeResultGridVirtualizesRowsAndKeepsDiffBindingsOffByDefault() => RunOnUiAsync(() =>
    {
        using var execution = new EditorExecutionState();
        var pane = new QueryResultsPane(execution);
        var window = new Window { Content = pane, Width = 1000, Height = 600, ShowInTaskbar = false, Opacity = 0 };
        using var rows = new DataTable();
        for (int column = 0; column < 30; column++)
        {
            rows.Columns.Add($"VALUE_{column + 1}", typeof(string));
        }
        for (int row = 0; row < 5_000; row++)
        {
            rows.Rows.Add([.. Enumerable.Range(0, 30)
                .Select(column => $"ROW-{row + 1:D5}-COLUMN-{column + 1:D2}-SAMPLE-VALUE")]);
        }

        try
        {
            window.Show();
            pane.ShowQueryResult(new QueryResult(rows, false, null), "performance demo");
            window.UpdateLayout();
            var grid = Assert.IsType<DataGrid>(pane.FindName("grid"));
            Assert.Equal(5_000, grid.Items.Count);
            Assert.True(grid.EnableRowVirtualization);
            Assert.True(grid.EnableColumnVirtualization);
            Assert.True(VirtualizingPanel.GetIsVirtualizing(grid));
            Assert.Equal(VirtualizationMode.Recycling, VirtualizingPanel.GetVirtualizationMode(grid));
            Assert.All(grid.Columns, column => Assert.True(column.Width.IsSizeToHeader));
            Assert.Null(grid.Columns[0].CellStyle);

            int realizedRows = Enumerable.Range(0, grid.Items.Count)
                .Count(index => grid.ItemContainerGenerator.ContainerFromIndex(index) is DataGridRow);
            Assert.InRange(realizedRows, 1, 100);

            grid.ScrollIntoView(grid.Items[^1]);
            window.UpdateLayout();
            realizedRows = Enumerable.Range(0, grid.Items.Count)
                .Count(index => grid.ItemContainerGenerator.ContainerFromIndex(index) is DataGridRow);
            Assert.InRange(realizedRows, 1, 100);
        }
        finally
        {
            window.Close();
        }
        return Task.CompletedTask;
    });

    [WindowsOracleFact]
    public Task OracleGridPerformanceQueryMeasuresRealGridScrolling() => RunOnUiAsync(async () =>
    {
        string sql = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "grid-performance-demo.oracle.sql"));
        string connectionString = OracleConnectionStrings.BuildDirect(
            "127.0.0.1", "15219", "FREEPDB1", "WORKBENCH_DEMO", "WorkbenchDemo123");
        var queryTimer = Stopwatch.StartNew();
        using var connection = new OracleConnection(connectionString);
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = await command.ExecuteReaderAsync();
        using var rows = new DataTable();
        rows.Load(reader);
        queryTimer.Stop();

        using var execution = new EditorExecutionState();
        var pane = new QueryResultsPane(execution);
        var window = new Window
        {
            Content = pane,
            Width = 1200,
            Height = 700,
            ShowActivated = false,
            ShowInTaskbar = false,
            Opacity = 0
        };
        try
        {
            window.Show();
            pane.ShowQueryResult(new QueryResult(rows, false, null), sql);
            window.UpdateLayout();
            var grid = Assert.IsType<DataGrid>(pane.FindName("grid"));
            Assert.Equal(5_000, grid.Items.Count);
            Assert.Equal(30, grid.Columns.Count);

            var jumpSamples = new List<double>(100);
            for (int index = 0; index < 100; index++)
            {
                var timer = Stopwatch.StartNew();
                int row = Math.Min((index + 1) * grid.Items.Count / 100, grid.Items.Count - 1);
                int column = index % 2 == 0 ? 0 : grid.Columns.Count - 1;
                grid.ScrollIntoView(grid.Items[row], grid.Columns[column]);
                grid.UpdateLayout();
                timer.Stop();
                jumpSamples.Add(timer.Elapsed.TotalMilliseconds);
            }

            var scrollViewer = Assert.IsType<ScrollViewer>(FindVisualDescendant<ScrollViewer>(grid));
            List<double> verticalWheelSamples = MeasureVerticalScroll(scrollViewer, grid, 3);
            List<double> verticalJumpSamples = MeasureVerticalScroll(scrollViewer, grid, 40);
            double[] orderedJumps = [.. jumpSamples.Order()];
            double[] orderedWheel = [.. verticalWheelSamples.Order()];
            double[] orderedVerticalJumps = [.. verticalJumpSamples.Order()];
            int realizedCells = FindVisualDescendants<DataGridCell>(grid).Count();
            output.WriteLine(
                $"Oracle sample query: {rows.Rows.Count:N0} rows × {rows.Columns.Count} columns in {queryTimer.Elapsed.TotalSeconds:F2}s. " +
                $"ScrollIntoView + UpdateLayout, 100 row/column jumps: median {orderedJumps[49]:F2}ms, " +
                $"p95 {orderedJumps[94]:F2}ms, max {orderedJumps[^1]:F2}ms. " +
                $"Vertical 3-row wheel steps: median {orderedWheel[49]:F2}ms, p95 {orderedWheel[94]:F2}ms, " +
                $"max {orderedWheel[^1]:F2}ms. 40-row jumps: median {orderedVerticalJumps[49]:F2}ms, " +
                $"p95 {orderedVerticalJumps[94]:F2}ms, max {orderedVerticalJumps[^1]:F2}ms. " +
                $"Realized cells: {realizedCells}.");
        }
        finally
        {
            window.Close();
        }
    });

    private static List<double> MeasureVerticalScroll(ScrollViewer scrollViewer, DataGrid grid, int rowsPerStep)
    {
        scrollViewer.ScrollToVerticalOffset(0);
        grid.UpdateLayout();
        var samples = new List<double>(100);
        for (int index = 0; index < 100; index++)
        {
            var timer = Stopwatch.StartNew();
            scrollViewer.ScrollToVerticalOffset(Math.Min((index + 1) * rowsPerStep, scrollViewer.ScrollableHeight));
            grid.UpdateLayout();
            timer.Stop();
            samples.Add(timer.Elapsed.TotalMilliseconds);
        }
        return samples;
    }

    [Fact]
    public Task GridZoomUsesTheEditorGesturesAndSavesItsOwnFontSize() => RunOnUiAsync(() =>
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.GridZoom.");
        string path = Path.Combine(directory.FullName, "workspace.json");
        var window = new MainWindow(path) { ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
        try
        {
            window.Show();
            var tabs = Assert.IsType<TabControl>(window.FindName("Tabs"));
            var editor = Assert.IsType<EditorTab>(Assert.IsType<TabItem>(tabs.SelectedItem).Tag);
            Assert.Null(editor.Tab.ToolTip);
            Assert.Null(editor.Sql.ToolTip);
            Assert.Null(Assert.IsType<Button>(window.FindName("ConnectionPicker")).ToolTip);
            Assert.DoesNotContain("Ctrl+", editor.Execute.ToolTip?.ToString() ?? "");
            Assert.DoesNotContain("F7", editor.Explain.ToolTip?.ToString() ?? "");
            Assert.Empty(editor.Format.InputGestureText);
            Assert.Empty(editor.RunWithStats.InputGestureText);
            Assert.Empty(editor.RunScript.InputGestureText);
            var results = Assert.IsType<DataGrid>(editor.Results.FindName("grid"));
            var comparison = Assert.IsType<DataGrid>(editor.Results.FindName("diffDetailsGrid"));
            Assert.Equal(DataGridClipboardCopyMode.ExcludeHeader, results.ClipboardCopyMode);
            Assert.Equal(DataGridClipboardCopyMode.ExcludeHeader, comparison.ClipboardCopyMode);
            Assert.Equal(WorkspaceState.DefaultGridFontSize, results.FontSize);
            Assert.Equal(results.FontSize, comparison.FontSize);
            Assert.Contains(results.InputBindings.OfType<KeyBinding>(),
                binding => binding.Key == Key.OemPlus && binding.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift));
            Assert.Contains(comparison.InputBindings.OfType<KeyBinding>(),
                binding => binding.Key == Key.Subtract && binding.Modifiers == ModifierKeys.Control);

            NavigationCommands.IncreaseZoom.Execute(null, results);
            Assert.Equal(WorkspaceState.DefaultGridFontSize + 1, results.FontSize);
            Assert.Equal(results.FontSize, comparison.FontSize);
            NavigationCommands.DecreaseZoom.Execute(null, comparison);
            Assert.Equal(WorkspaceState.DefaultGridFontSize, results.FontSize);
            NavigationCommands.IncreaseZoom.Execute(null, comparison);
            Assert.Equal(WorkspaceState.DefaultEditorFontSize, editor.Sql.FontSize);

            window.Close();
            var state = new WorkspaceStore(path).Load();
            Assert.Equal(WorkspaceState.DefaultGridFontSize + 1, state.GridFontSize);
            Assert.Equal(WorkspaceState.DefaultEditorFontSize, state.EditorFontSize);
        }
        finally
        {
            if (window.IsVisible)
            {
                window.Close();
            }
            directory.Delete(recursive: true);
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task GridZoomRestoresColumnWidthsWhenReturningToTheOriginalFontSize() => RunOnUiAsync(() =>
    {
        using var execution = new EditorExecutionState();
        var pane = new QueryResultsPane(execution);
        var window = new Window { Content = pane, Width = 900, Height = 450, ShowInTaskbar = false, Opacity = 0 };
        using var rows = new DataTable();
        rows.Columns.Add("Payload", typeof(string));
        rows.Rows.Add(new string('W', 60));

        try
        {
            window.Show();
            pane.ShowQueryResult(new QueryResult(rows, false, null), "select");
            window.UpdateLayout();
            var grid = Assert.IsType<DataGrid>(pane.FindName("grid"));
            double originalWidth = grid.Columns[0].ActualWidth;

            for (int step = 0; step < 5; step++)
            {
                pane.SetGridFontSize(grid.FontSize + 1);
                window.UpdateLayout();
            }
            Assert.True(grid.Columns[0].ActualWidth > originalWidth);

            for (int step = 0; step < 5; step++)
            {
                pane.SetGridFontSize(grid.FontSize - 1);
                window.UpdateLayout();
            }

            Assert.Equal(originalWidth, grid.Columns[0].ActualWidth, precision: 2);

            using var fetchedRows = new DataTable();
            fetchedRows.Columns.Add("Payload", typeof(string));
            fetchedRows.Rows.Add(new string('W', 90));
            pane.AppendFetchedRows(Assert.IsType<QueryResultsViewModel.DisplayedResult>(pane.ActiveResult),
                new QueryResult(fetchedRows, false, null));
            Assert.True(grid.Columns[0].Width.IsAuto);
        }
        finally
        {
            window.Close();
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task VimResultNavigationMovesAndSearchesVisibleCells() => RunOnUiAsync(() =>
    {
        using var execution = new EditorExecutionState();
        var pane = new QueryResultsPane(execution);
        var window = new Window { Content = pane, Width = 1000, Height = 450, ShowInTaskbar = false, Opacity = 0 };
        using var rows = new DataTable();
        rows.Columns.Add("Name", typeof(string));
        rows.Columns.Add("Status", typeof(string));
        rows.Rows.Add("alpha", "ready");
        rows.Rows.Add("beta", "waiting");
        rows.Rows.Add("gamma", "ready");

        try
        {
            window.Show();
            pane.ShowQueryResult(new QueryResult(rows, false, null), "select");
            window.UpdateLayout();
            var grid = Assert.IsType<DataGrid>(pane.FindName("grid"));
            var search = Assert.IsType<TextBox>(pane.FindName("vimSearchInput"));
            pane.FocusVimGrid();
            Assert.Same(grid.Columns[0], grid.CurrentCell.Column);

            Assert.True(pane.HandleVimKey(Key.J, ModifierKeys.None));
            Assert.True(pane.HandleVimKey(Key.L, ModifierKeys.None));
            Assert.Same(grid.Items[1], grid.CurrentCell.Item);
            Assert.Same(grid.Columns[1], grid.CurrentCell.Column);

            Assert.True(pane.HandleVimKey(Key.OemQuestion, ModifierKeys.None));
            Assert.True(search.IsKeyboardFocusWithin);
            search.Text = "READY";
            Assert.True(pane.HandleVimKey(Key.Enter, ModifierKeys.None));
            Assert.Equal("gamma", Assert.IsType<DataRowView>(grid.CurrentCell.Item)[0]);
            Assert.Same(grid.Columns[1], grid.CurrentCell.Column);
            Assert.True(pane.HandleVimKey(Key.N, ModifierKeys.None));
            Assert.Same(grid.Items[0], grid.CurrentCell.Item);
            Assert.True(pane.HandleVimKey(Key.N, ModifierKeys.Shift));
            Assert.Same(grid.Items[2], grid.CurrentCell.Item);
            Assert.Equal(3, grid.Items.Count);

            Assert.True(pane.HandleVimKey(Key.G, ModifierKeys.None));
            Assert.True(pane.HandleVimKey(Key.G, ModifierKeys.None));
            Assert.Same(grid.Items[0], grid.CurrentCell.Item);
            Assert.True(pane.HandleVimKey(Key.O, ModifierKeys.Control));
            Assert.Same(grid.Items[2], grid.CurrentCell.Item);
            Assert.True(pane.HandleVimKey(Key.I, ModifierKeys.Control));
            Assert.Same(grid.Items[0], grid.CurrentCell.Item);

            Assert.True(pane.HandleVimKey(Key.D2, ModifierKeys.None));
            Assert.True(pane.HandleVimKey(Key.J, ModifierKeys.None));
            Assert.Same(grid.Items[2], grid.CurrentCell.Item);
            Assert.True(pane.HandleVimKey(Key.D4, ModifierKeys.Shift));
            Assert.Same(grid.Columns[1], grid.CurrentCell.Column);
            Assert.True(pane.HandleVimKey(Key.D0, ModifierKeys.None));
            Assert.Same(grid.Columns[0], grid.CurrentCell.Column);
            Assert.True(pane.HandleVimKey(Key.F, ModifierKeys.None));
            grid.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, grid, "r"))
            {
                RoutedEvent = TextCompositionManager.PreviewTextInputEvent
            });
            Assert.Same(grid.Columns[1], grid.CurrentCell.Column);

            pane.RememberVimCell();
            Assert.IsType<TextBox>(pane.FindName("resultFilter")).Focus();
            pane.FocusVimGrid();
            Assert.Same(grid.Items[2], grid.CurrentCell.Item);
            Assert.Same(grid.Columns[1], grid.CurrentCell.Column);
        }
        finally
        {
            window.Close();
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task DiffDetailsFollowTheSelectedRowAndShowOnlyChangedValues() => RunOnUiAsync(() =>
    {
        using var execution = new EditorExecutionState();
        var pane = new QueryResultsPane(execution);
        var window = new Window { Content = pane, Width = 1000, Height = 450, ShowInTaskbar = false, Opacity = 0 };
        using var rows = new DataTable();
        rows.Columns.Add("ID", typeof(int));
        rows.Columns.Add("Stable", typeof(string));
        rows.Columns.Add("Note", typeof(string));
        rows.Rows.Add(1, "same", DBNull.Value);
        rows.Rows.Add(2, "same", "");
        rows.Rows.Add(3, "same", "reviewed");
        try
        {
            window.Show();
            pane.ShowQueryResult(new QueryResult(rows, false, null), "select");
            window.UpdateLayout();
            var grid = Assert.IsType<DataGrid>(pane.FindName("grid"));
            var toggle = Assert.IsType<CheckBox>(pane.FindName("diffModeToggle"));
            var details = Assert.IsType<DataGrid>(pane.FindName("diffDetailsGrid"));
            var splitter = Assert.IsType<GridSplitter>(pane.FindName("diffDetailsSplitter"));
            var detailsColumn = Assert.IsType<ColumnDefinition>(pane.FindName("diffDetailsColumn"));
            var direction = Assert.IsType<ComboBox>(pane.FindName("diffDirection"));
            var filter = Assert.IsType<TextBox>(pane.FindName("diffFilter"));
            Assert.False(details.IsVisible);
            toggle.IsChecked = true;
            Assert.True(details.IsVisible);
            Assert.True(splitter.IsVisible);
            Assert.Equal(GridResizeDirection.Columns, splitter.ResizeDirection);
            Assert.Equal(GridResizeBehavior.PreviousAndNext, splitter.ResizeBehavior);
            detailsColumn.Width = new GridLength(420);
            window.UpdateLayout();
            toggle.IsChecked = false;
            window.UpdateLayout();
            Assert.False(splitter.IsVisible);
            toggle.IsChecked = true;
            window.UpdateLayout();
            Assert.Equal(420, detailsColumn.ActualWidth, precision: 0);

            pane.FocusVimGrid();
            Assert.Collection(details.Items.Cast<QueryResultsPane.CellDifference>(),
                id => Assert.Equal(new("ID", "1", "2"), id),
                note => Assert.Equal(new("Note", "NULL", "\"\""), note));

            pane.FocusDiffDetails();
            Assert.True(pane.HasDiffDetailsFocus);
            Assert.True(pane.HandleVimKey(Key.G, ModifierKeys.Shift));
            Assert.Same(details.Items[1], details.CurrentCell.Item);
            Assert.True(pane.HandleVimKey(Key.L, ModifierKeys.None));
            Assert.Same(details.Columns[1], details.CurrentCell.Column);
            Assert.True(pane.HandleVimKey(Key.L, ModifierKeys.None));
            Assert.True(pane.HandleVimKey(Key.OemQuestion, ModifierKeys.None));
            Assert.IsType<TextBox>(pane.FindName("vimSearchInput")).Text = "NULL";
            Assert.True(pane.HandleVimKey(Key.Enter, ModifierKeys.None));
            Assert.Same(details.Items[1], details.CurrentCell.Item);
            Assert.Same(details.Columns[1], details.CurrentCell.Column);
            pane.RememberVimCell();
            pane.FocusVimGrid();
            Assert.Same(grid.Items[0], grid.CurrentCell.Item);

            pane.HandleVimKey(Key.J, ModifierKeys.None);
            Assert.Equal(new QueryResultsPane.CellDifference("Note", "\"\"", "reviewed"), details.Items[1]);
            direction.SelectedIndex = 1;
            Assert.Equal("Row above", details.Columns[2].Header);
            Assert.Equal(new QueryResultsPane.CellDifference("Note", "\"\"", "NULL"), details.Items[1]);
            filter.Text = "note";
            Assert.Single(details.Items);
            filter.Text = "";
            var detailsView = Assert.IsAssignableFrom<ICollectionView>(details.ItemsSource);
            detailsView.SortDescriptions.Add(new SortDescription("Column", ListSortDirection.Descending));
            Assert.Equal("Note", Assert.IsType<QueryResultsPane.CellDifference>(details.Items[0]).Column);
            direction.SelectedIndex = 0;
            Assert.Equal(new QueryResultsPane.CellDifference("Note", "\"\"", "reviewed"), details.Items[0]);
            detailsView.SortDescriptions.Clear();
            pane.HandleVimKey(Key.J, ModifierKeys.None);
            Assert.Empty(details.Items);
            Assert.Equal("The last visible row has no next row.",
                Assert.IsType<TextBlock>(pane.FindName("diffDetailsStatus")).Text);
            var viewModel = Assert.IsType<QueryResultsViewModel>(pane.DataContext);
            viewModel.SortBy(0);
            viewModel.SortBy(0);
            grid.CurrentCell = new DataGridCellInfo(grid.Items[1], grid.Columns[0]);
            Assert.Equal(new QueryResultsPane.CellDifference("Note", "\"\"", "NULL"), details.Items[1]);
            toggle.IsChecked = false;
            Assert.False(details.IsVisible);
        }
        finally
        {
            window.Close();
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task DiffGridShortcutsToggleCompareSortAndFilter() => RunOnUiAsync(() =>
    {
        using var execution = new EditorExecutionState();
        var pane = new QueryResultsPane(execution);
        var window = new Window { Content = pane, Width = 1000, Height = 450, ShowInTaskbar = false, Opacity = 0 };
        using var rows = new DataTable();
        rows.Columns.Add("ID", typeof(int));
        rows.Columns.Add("Note", typeof(string));
        rows.Rows.Add(1, "first");
        rows.Rows.Add(2, "second");
        rows.Rows.Add(3, "third");
        try
        {
            window.Show();
            pane.ShowQueryResult(new QueryResult(rows, false, null), "select");
            window.UpdateLayout();
            var grid = Assert.IsType<DataGrid>(pane.FindName("grid"));
            var diff = Assert.IsType<DataGrid>(pane.FindName("diffDetailsGrid"));
            var filter = Assert.IsType<TextBox>(pane.FindName("diffFilter"));
            var direction = Assert.IsType<ComboBox>(pane.FindName("diffDirection"));
            var modifiers = ModifierKeys.Control | ModifierKeys.Shift;
            pane.FocusVimGrid();
            Assert.False(pane.HandleResultsShortcut(Key.F6, ModifierKeys.None));
            Assert.True(pane.HandleResultsShortcut(Key.E, modifiers));
            var custom = new WorkbenchShortcuts();
            Assert.NotNull(custom.Assign(ShortcutAction.Export, new ShortcutKey(Key.D, modifiers)));
            Assert.NotNull(custom.Assign(ShortcutAction.Export, new ShortcutKey(Key.F1)));
            Assert.Null(custom.Assign(ShortcutAction.Export, new ShortcutKey(Key.F8)));
            var restored = new WorkbenchShortcuts();
            restored.Load(custom.Save());
            Assert.Equal("F8", restored.Display(ShortcutAction.Export));
            Assert.True(pane.HandleResultsShortcut(Key.F8, ModifierKeys.None, restored));
            Assert.False(pane.HandleResultsShortcut(Key.E, modifiers, restored));
            Assert.False(pane.HandleResultsShortcut(Key.F6, ModifierKeys.None, restored));
            Assert.Null(restored.Reset(ShortcutAction.Export));
            Assert.True(pane.HandleResultsShortcut(Key.E, modifiers, restored));
            Assert.False(pane.HandleResultsShortcut(Key.F6, ModifierKeys.None, restored));
            Assert.True(pane.HandleResultsShortcut(Key.D, modifiers));
            Assert.True(pane.HandleVimKey(Key.J, ModifierKeys.None));
            Assert.True(pane.HandleResultsShortcut(Key.R, modifiers));
            Assert.Equal(1, direction.SelectedIndex);
            Assert.Equal(new QueryResultsPane.CellDifference("Note", "second", "first"), diff.Items[1]);

            pane.FocusDiffDetails();
            Assert.True(pane.HandleResultsShortcut(Key.O, modifiers));
            Assert.True(pane.HandleResultsShortcut(Key.O, modifiers));
            Assert.Equal("Note", Assert.IsType<QueryResultsPane.CellDifference>(diff.Items[0]).Column);
            Assert.True(pane.HandleResultsShortcut(Key.F, modifiers));
            Assert.True(filter.IsKeyboardFocusWithin);
            filter.Text = "Note";
            Assert.Single(diff.Items);
            Assert.True(pane.HandleResultsShortcut(Key.Enter, ModifierKeys.None));
            Assert.True(pane.HasDiffDetailsFocus);

            Assert.True(pane.HandleResultsShortcut(Key.D, modifiers));
            Assert.True(grid.IsKeyboardFocusWithin);
            Assert.False(diff.IsVisible);
        }
        finally
        {
            window.Close();
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task DiffModeHighlightsChangedCellsInTheSelectedDirection() => RunOnUiAsync(() =>
    {
        using var execution = new EditorExecutionState();
        var pane = new QueryResultsPane(execution);
        var window = new Window { Content = pane, Width = 1000, Height = 450, ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
        var rows = new DataTable();
        rows.Columns.Add("Label", typeof(string));
        rows.Columns.Add("Stable", typeof(string));
        rows.Columns.Add("Amount", typeof(int));
        rows.Rows.Add(DBNull.Value, "same", 10);
        rows.Rows.Add("", "same", 10);
        rows.Rows.Add("other", "same", 20);

        try
        {
            window.Show();
            pane.ShowQueryResult(new QueryResult(rows, false, null), "select");
            var grid = Assert.IsType<DataGrid>(pane.FindName("grid"));
            var filter = Assert.IsType<TextBox>(pane.FindName("resultFilter"));
            var toggle = Assert.IsType<CheckBox>(pane.FindName("diffModeToggle"));
            var changedColumns = Assert.IsType<CheckBox>(pane.FindName("changedColumnsToggle"));
            var direction = Assert.IsType<ComboBox>(pane.FindName("diffDirection"));
            var viewModel = Assert.IsType<QueryResultsViewModel>(pane.DataContext);
            Assert.Null(grid.Columns[0].CellStyle);
            toggle.IsChecked = true;
            Assert.NotNull(grid.Columns[0].CellStyle);
            window.UpdateLayout();

            Assert.Equal(FontWeights.Bold, CellWeight(0, 0));
            Assert.Equal(FontWeights.Bold, CellWeight(1, 0));
            Assert.Equal(Visibility.Collapsed, grid.Columns[1].Visibility);
            Assert.Equal(FontWeights.Bold, CellWeight(1, 2));
            Assert.Equal(FontWeights.Normal, CellWeight(2, 2));

            direction.SelectedIndex = 1;
            Assert.Equal(FontWeights.Normal, CellWeight(0, 0));
            Assert.Equal(FontWeights.Normal, CellWeight(1, 2));
            Assert.Equal(FontWeights.Bold, CellWeight(2, 2));
            direction.SelectedIndex = 0;
            Assert.Equal(FontWeights.Bold, CellWeight(1, 2));

            changedColumns.IsChecked = false;
            Assert.Equal(Visibility.Visible, grid.Columns[1].Visibility);
            changedColumns.IsChecked = true;
            viewModel.SortBy(2);
            viewModel.SortBy(2);
            window.UpdateLayout();
            Assert.Equal(FontWeights.Bold, CellWeight(0, 2));
            Assert.Equal(FontWeights.Normal, CellWeight(1, 2));
            Assert.Equal(FontWeights.Normal, CellWeight(2, 2));

            filter.Text = "other";
            window.UpdateLayout();
            Assert.Single(grid.Items);
            Assert.Equal(FontWeights.Normal, CellWeight(0, 0));
            Assert.Equal(Visibility.Collapsed, grid.Columns[2].Visibility);

            filter.Text = "";
            toggle.IsChecked = false;
            Assert.Null(grid.Columns[0].CellStyle);
            window.UpdateLayout();
            Assert.Equal(Visibility.Visible, grid.Columns[1].Visibility);
            Assert.Equal(FontWeights.Normal, CellWeight(1, 0));

            FontWeight CellWeight(int row, int column) =>
                Assert.IsType<TextBlock>(grid.Columns[column].GetCellContent(grid.Items[row])).FontWeight;
        }
        finally
        {
            window.Close();
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task ResultFilterBindingRestoresEachStatementFilter() => RunOnUiAsync(async () =>
    {
        using var execution = new EditorExecutionState();
        var pane = new QueryResultsPane(execution);
        var window = new Window { Content = pane, ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
        var first = new DataTable();
        first.Columns.Add("NAME", typeof(string));
        first.Rows.Add("alpha");
        first.Rows.Add("beta");
        var second = first.Clone();
        second.Rows.Add("gamma");
        try
        {
            window.Show();
            pane.AddScriptResult(1, new QueryResult(first, false, null), "first");
            var filter = Assert.IsType<TextBox>(pane.FindName("resultFilter"));
            var grid = Assert.IsType<DataGrid>(pane.FindName("grid"));
            filter.Text = "alpha";
            Assert.Single(grid.Items);

            pane.AddScriptResult(2, new QueryResult(second, false, null), "second");
            Assert.Empty(filter.Text);
            var tabs = Assert.IsType<TabControl>(pane.FindName("scriptResults"));
            tabs.SelectedIndex = 0;
            Assert.Equal("alpha", filter.Text);
            Assert.Single(grid.Items);

            Invoke(FindButton(pane, "Clear"));
            await WaitUntilAsync(() => filter.Text.Length == 0);
            Assert.Empty(filter.Text);
            Assert.Equal(2, grid.Items.Count);
        }
        finally
        {
            window.Close();
        }
    });

    [WindowsOracleFact]
    public Task TabsKeepTheirProfilesAndResultsWhenReconnectingAndPaging() => RunOnUiAsync(async () =>
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.WpfOracle.");
        try
        {
            string path = Path.Combine(directory.FullName, "workspace.json");
            string password = WindowsSavedPassword.Protect("WorkbenchDemo123");
            var first = new Profile("First demo", "127.0.0.1", "15219", "FREEPDB1", "WORKBENCH_DEMO", password);
            var second = first with { Name = "Second demo", Host = "localhost" };
            var store = new WorkspaceStore(path);
            store.Save(new WorkspaceState(first, Documents:
            [
                new ScriptDocument("SELECT LEVEL AS id FROM dual CONNECT BY LEVEL <= 205 ORDER BY id", null, null, false,
                    ConnectionProfile: first with { ProtectedPassword = null }),
                new ScriptDocument("SELECT 'second tab' AS label FROM dual", null, null, false,
                    ConnectionProfile: second with { ProtectedPassword = null })
            ], Profiles: [first, second]));

            var window = new MainWindow(path) { ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
            try
            {
                window.Show();
                var tabs = Assert.IsType<TabControl>(window.FindName("Tabs"));
                var reconnect = Assert.IsType<Button>(window.FindName("ConnectButton"));
                var picker = Assert.IsType<Button>(window.FindName("ConnectionPicker"));

                tabs.SelectedIndex = 0;
                Assert.StartsWith("First demo", Assert.IsType<string>(picker.Content), StringComparison.Ordinal);
                var firstPane = Assert.IsType<DependencyObject>(tabs.SelectedContent, exactMatch: false);
                var firstResults = Assert.Single(Descendants(firstPane).OfType<DataGrid>());
                Invoke(picker);
                var menu = Assert.IsType<ContextMenu>(picker.ContextMenu);
                var firstProfile = Assert.Single(menu.Items.OfType<MenuItem>(),
                    item => AutomationProperties.GetName(item) == first.Name);
                Assert.NotNull(firstProfile.Command);
                firstProfile.Command.Execute(firstProfile.CommandParameter);
                menu.IsOpen = false;
                await RunConnectedTabAsync(firstPane);
                Assert.Equal(200, firstResults.Items.Count);
                Invoke(FindButton(firstPane, "Fetch next 200"));
                await WaitUntilAsync(() => firstResults.Items.Count == 205);

                var filter = Assert.Single(Descendants(firstPane).OfType<TextBox>(),
                    box => AutomationProperties.GetName(box) == "Filter fetched rows");
                filter.Text = "205";
                var row = Assert.IsType<DataRowView>(Assert.Single(firstResults.Items.Cast<object>()));
                Assert.Equal(205, Convert.ToInt32(row[0], CultureInfo.InvariantCulture));

                tabs.SelectedIndex = 1;
                Assert.StartsWith("Second demo", Assert.IsType<string>(picker.Content), StringComparison.Ordinal);
                var secondPane = Assert.IsType<DependencyObject>(tabs.SelectedContent, exactMatch: false);
                var secondResults = Assert.Single(Descendants(secondPane).OfType<DataGrid>());
                Invoke(reconnect);
                await RunConnectedTabAsync(secondPane);
                var otherRow = Assert.IsType<DataRowView>(Assert.Single(secondResults.Items.Cast<object>()));
                Assert.Equal("second tab", otherRow[0]);

                tabs.SelectedIndex = 0;
                Assert.StartsWith("First demo", Assert.IsType<string>(picker.Content), StringComparison.Ordinal);
                Assert.Equal("205", filter.Text);
                Assert.Single(firstResults.Items);

                string workbookPath = Path.Combine(directory.FullName, "filtered.xlsx");
                var saveDialog = SaveWorkbookThroughDialogAsync(window, workbookPath);
                Invoke(FindButton(firstPane, "Export Excel…"));
                await saveDialog;
                var feedback = Assert.Single(Descendants(firstPane).OfType<TextBox>(),
                    box => AutomationProperties.GetName(box) == "SQL execution feedback");
                await WaitUntilAsync(() => feedback.Text.StartsWith("Exported 1 visible row", StringComparison.Ordinal));
                using var workbook = SpreadsheetDocument.Open(workbookPath, false);
                var sheet = Assert.Single(workbook.WorkbookPart!.WorksheetParts);
                Assert.Equal(ExpectedFilteredSheetCells, sheet.Worksheet!.Descendants<Cell>().Select(cell => cell.InnerText));

                async Task RunConnectedTabAsync(DependencyObject pane)
                {
                    var run = FindButton(pane, "Run");
                    await WaitUntilAsync(() => reconnect.Visibility == Visibility.Collapsed && run.IsEnabled);
                    Invoke(run);
                    await WaitUntilAsync(() => Assert.Single(Descendants(pane).OfType<DataGrid>()).Items.Count > 0 && run.IsEnabled);
                }
            }
            finally
            {
                window.Close();
            }

            var history = new QueryHistoryStore(Path.ChangeExtension(path, ".history.json")).Read();
            Assert.Contains(history, item => item.Connection.Name == "First demo" && item.Sql.Contains("LEVEL", StringComparison.Ordinal));
            Assert.Contains(history, item => item.Connection.Name == "Second demo" && item.Sql.Contains("second tab", StringComparison.Ordinal));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    });

    [WindowsOracleFact]
    public Task ScriptKeepsCompletedResultsAfterAnOracleErrorAndCanRunAgain() => RunOnUiAsync(async () =>
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.Script.");
        try
        {
            string path = Path.Combine(directory.FullName, "workspace.json");
            var profile = new Profile("Demo", "127.0.0.1", "15219", "FREEPDB1", "WORKBENCH_DEMO",
                WindowsSavedPassword.Protect("WorkbenchDemo123"));
            var store = new WorkspaceStore(path);
            var document = new ScriptDocument(
                "SELECT LEVEL AS id FROM dual CONNECT BY LEVEL <= 450 ORDER BY id;\n" +
                "SELECT 'second result' AS label FROM dual;\nSELECT 1 / 0 FROM dual;",
                null, null, false, ConnectionProfile: profile with { ProtectedPassword = null });
            store.Save(new WorkspaceState(profile, Documents: [document], Profiles: [profile]));
            var window = new MainWindow(path) { ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
            try
            {
                window.Show();
                var tabs = Assert.IsType<TabControl>(window.FindName("Tabs"));
                var pane = Assert.IsType<DependencyObject>(tabs.SelectedContent, exactMatch: false);
                var run = FindButton(pane, "Run");
                var reconnect = Assert.IsType<Button>(window.FindName("ConnectButton"));
                Invoke(reconnect);
                await WaitUntilAsync(() => reconnect.Visibility == Visibility.Collapsed && run.IsEnabled);

                var options = Assert.Single(Descendants(pane).OfType<Button>(),
                    button => AutomationProperties.GetName(button) == "SQL actions");
                var menu = Assert.IsType<ContextMenu>(options.ContextMenu);
                options.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, options));
                Assert.True(menu.IsOpen);
                var runScript = Assert.Single(menu.Items.OfType<MenuItem>(), item => Equals(item.Header, "Run script"));
                var results = Assert.Single(Descendants(pane).OfType<DataGrid>());
                var resultTabs = Assert.Single(Descendants(pane).OfType<TabControl>(),
                    control => AutomationProperties.GetName(control) == "Script result tabs");
                var feedback = Assert.Single(Descendants(pane).OfType<TextBox>(),
                    box => AutomationProperties.GetName(box) == "SQL execution feedback");
                menu.IsOpen = false;
                Assert.NotNull(runScript.Command);
                runScript.Command.Execute(runScript.CommandParameter);
                await WaitUntilAsync(() => runScript.IsEnabled && feedback.Text.Contains("ORA-01476", StringComparison.Ordinal));
                Assert.Contains("Stopped after 2 of 3 statements", feedback.Text, StringComparison.Ordinal);
                Assert.Equal(2, resultTabs.Items.Count);
                Assert.Equal("second result", Assert.IsType<DataRowView>(Assert.Single(results.Items.Cast<object>()))[0]);

                resultTabs.SelectedIndex = 0;
                Assert.Equal(200, results.Items.Count);
                var fetchAll = FindButton(pane, "Fetch all rows");
                Invoke(fetchAll);
                await WaitUntilAsync(() => results.Items.Count == 450 && run.IsEnabled);
                Assert.Equal(450, Convert.ToInt32(Assert.IsType<DataRowView>(results.Items[449])[0], CultureInfo.InvariantCulture));
                Assert.False(fetchAll.IsEnabled);

                var editor = Assert.Single(Descendants(pane).OfType<TextEditor>());
                editor.Text = "SELECT 99 FROM dual";
                Invoke(run);
                await WaitUntilAsync(() => run.IsEnabled && results.Items.Count == 1);
                Assert.Equal(99, Convert.ToInt32(Assert.IsType<DataRowView>(results.Items[0])[0], CultureInfo.InvariantCulture));
                Assert.Empty(resultTabs.Items);
            }
            finally
            {
                window.Close();
            }

            var history = new QueryHistoryStore(Path.ChangeExtension(path, ".history.json")).Read();
            Assert.Contains(history, item => item.Outcome == "Failed" && item.Sql.Contains("1 / 0", StringComparison.Ordinal));
            Assert.Contains(history, item => item.Outcome == "Succeeded" && item.Sql == "SELECT 99 FROM dual");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    });

    [Fact]
    public Task HistoryCombinesConnectionDateAndSearchFilters() => RunOnUiAsync(() =>
    {
        var first = new Profile("First", "localhost", "1521", "FREEPDB1", "demo");
        var second = first with { Name = "Second" };
        var date = new DateTime(2025, 10, 2);
        QueryHistoryEntry[] entries =
        [
            new(date, first, "SELECT 1 FROM dual", "Succeeded", TimeSpan.Zero),
            new(date.AddHours(2), first, "SELECT 2 FROM dual", "Failed", TimeSpan.Zero),
            new(date.AddDays(-1), first, "SELECT 3 FROM dual", "Failed", TimeSpan.Zero),
            new(date, second, "SELECT 4 FROM dual", "Failed", TimeSpan.Zero)
        ];
        var window = new QueryHistoryWindow(entries);
        try
        {
            window.Show();
            var grid = Assert.IsType<DataGrid>(window.FindName("Entries"));
            var connections = Assert.IsType<ComboBox>(window.FindName("Connections"));
            var startedOn = Assert.IsType<Calendar>(window.FindName("StartedOn"));
            var search = Assert.IsType<TextBox>(window.FindName("Filter"));
            var preview = Assert.IsType<TextBox>(window.FindName("SqlPreview"));

            Assert.Equal(4, grid.Items.Count);
            connections.SelectedItem = entries[0].Target;
            Assert.Equal(3, grid.Items.Count);
            startedOn.SelectedDate = date;
            Assert.Equal(2, grid.Items.Count);
            search.Text = "FAILED";
            Assert.Equal(entries[1], Assert.Single(grid.Items.Cast<QueryHistoryEntry>()));
            Assert.Equal(entries[1].Sql, preview.Text);
            search.Text = "nothing matches";
            Assert.Empty(grid.Items);
            Assert.Empty(preview.Text);
        }
        finally
        {
            window.Close();
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task ConnectionDialogValidatesProfilesAndLoadsTnsAliases() => RunOnUiAsync(async () =>
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.TnsDialog.");
        try
        {
            File.WriteAllText(Path.Combine(directory.FullName, "tnsnames.ora"), """
                QA_DB = (DESCRIPTION=(ADDRESS=(PROTOCOL=TCP)(HOST=localhost)(PORT=15219))(CONNECT_DATA=(SERVICE_NAME=FREEPDB1)))
                STAGING_DB = (DESCRIPTION=(ADDRESS=(PROTOCOL=TCP)(HOST=localhost)(PORT=15219))(CONNECT_DATA=(SERVICE_NAME=FREEPDB1)))
                """);
            var direct = new Profile("Direct", "localhost", "15219", "FREEPDB1", "WORKBENCH_DEMO");
            var tns = direct with { Name = "TNS", ConnectionAlias = "STAGING_DB", AliasDirectory = directory.FullName };
            Assert.Equal(ExpectedTnsAliases, DatabaseProviderCatalog.Default.ReadConnectionAliases(directory.FullName));
            var dialog = new ConnectionDialog([direct, tns], tns, null);
            try
            {
                dialog.Show();
                var alias = Assert.IsType<ComboBox>(dialog.FindName("ConnectionAlias"));
                Assert.Equal("Oracle", DatabaseProviderCatalog.Default.Name);
                Assert.True(Assert.IsType<RadioButton>(dialog.FindName("AliasMode")).IsChecked);
                var aliasStatus = Assert.IsType<TextBlock>(dialog.FindName("AliasListStatus"));
                await WaitUntilAsync(() => alias.Items.Count == 2 || aliasStatus.Text.Length > 0);
                Assert.True(alias.Items.Count == 2, aliasStatus.Text);
                Assert.Equal("STAGING_DB", alias.Text);
                Assert.Equal(ExpectedTnsAliases, alias.Items.Cast<string>());

                var saved = Assert.IsType<ComboBox>(dialog.FindName("SavedProfiles"));
                saved.SelectedItem = direct;
                Assert.True(Assert.IsType<RadioButton>(dialog.FindName("DirectMode")).IsChecked);
                Assert.Equal("localhost", Assert.IsType<TextBox>(dialog.FindName("Host")).Text);

                var idle = Assert.IsType<TextBox>(dialog.FindName("IdleDisconnectMinutes"));
                var feedback = Assert.IsType<TextBox>(dialog.FindName("Feedback"));
                var save = Assert.IsType<Button>(dialog.FindName("SaveProfileButton"));
                idle.Text = "-1";
                Invoke(save);
                await WaitUntilAsync(() => feedback.Text.Contains("whole number", StringComparison.Ordinal));
                Assert.Contains(direct, dialog.Profiles);

                idle.Text = "5";
                Invoke(save);
                await WaitUntilAsync(() => feedback.Text == "Profile saved.");
                Assert.Contains(dialog.Profiles, profile => profile is { Name: "Direct", IdleDisconnectMinutes: 5 });
                Assert.Contains(tns, dialog.Profiles);

                var providers = Assert.IsType<ComboBox>(dialog.FindName("ProviderPicker"));
                Assert.Contains("Oracle", providers.Items.Cast<SqlWorkbench.DatabaseProviders.IDatabaseProvider>().Select(provider => provider.Name));
                Assert.Contains("SQL Server", providers.Items.Cast<SqlWorkbench.DatabaseProviders.IDatabaseProvider>().Select(provider => provider.Name));
                providers.SelectedItem = providers.Items.Cast<SqlWorkbench.DatabaseProviders.IDatabaseProvider>()
                    .Single(provider => provider.Id == "SQL Server");
                Assert.Equal("1433", Assert.IsType<TextBox>(dialog.FindName("Port")).Text);
                Assert.Equal(Visibility.Visible, Assert.IsType<CheckBox>(dialog.FindName("TrustServerCertificate")).Visibility);
                Assert.Equal(Visibility.Collapsed, Assert.IsType<StackPanel>(dialog.FindName("AliasConnectionModes")).Visibility);
            }
            finally
            {
                dialog.Close();
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    });

    private static async Task RunOnUiAsync(Func<Task> action)
    {
        var dispatcher = await Ui.Value.WaitAsync(TimeSpan.FromSeconds(10));
        await dispatcher.InvokeAsync(action).Task.Unwrap().WaitAsync(TimeSpan.FromSeconds(60));
    }

    private static Task<Dispatcher> StartDispatcher()
    {
        var ready = new TaskCompletionSource<Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.Resources.Add("SelectableFeedback", new Style(typeof(TextBox)));
                WorkbenchTheme.Apply(false);
                ready.SetResult(Dispatcher.CurrentDispatcher);
                Dispatcher.Run();
            }
            catch (Exception error)
            {
                ready.TrySetException(error);
            }
        })
        { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task;
    }

    private static Button FindButton(DependencyObject root, string name) =>
        Assert.Single(Descendants(root).OfType<Button>(), button => Equals(button.Content, name));

    private static void Invoke(Button button)
    {
        if (button.Command is { } command)
        {
            Assert.True(command.CanExecute(button.CommandParameter));
            command.Execute(button.CommandParameter);
            return;
        }

        var peer = new ButtonAutomationPeer(button);
        Assert.IsType<IInvokeProvider>(peer.GetPattern(PatternInterface.Invoke), exactMatch: false).Invoke();
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        while (!condition())
        {
            await Task.Delay(30, timeout.Token);
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }

    private static T? FindVisualDescendant<T>(DependencyObject parent) where T : DependencyObject =>
        FindVisualDescendants<T>(parent).FirstOrDefault();

    private static IEnumerable<T> FindVisualDescendants<T>(DependencyObject parent) where T : DependencyObject
    {
        int childCount = VisualTreeHelper.GetChildrenCount(parent);
        for (int index = 0; index < childCount; index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, index);
            if (child is T target)
            {
                yield return target;
            }
            foreach (T descendant in FindVisualDescendants<T>(child))
            {
                yield return descendant;
            }
        }
    }
}

internal sealed class WindowsOracleFactAttribute : FactAttribute
{
    public WindowsOracleFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("SQL_WORKBENCH_ORACLE_DEMO") != "1")
        {
            Skip = "Set SQL_WORKBENCH_ORACLE_DEMO=1 to run this test against the local Oracle demo.";
        }
    }
}
