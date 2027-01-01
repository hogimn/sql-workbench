using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Data;
using System.Windows.Media;
using System.ComponentModel;

using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Editing;

using FluentButton = Wpf.Ui.Controls.Button;

namespace SqlWorkbench.Editor;

internal sealed class EditorTab : IConnectionTab, IQueryExecutionTab
{
    private readonly string defaultTitle;
    private readonly TabRenameEditor renameEditor = new();
    private readonly EditorTabCommandBar commandBar = new();
    public bool IsModified => ViewModel?.IsModified == true;
    public string Name => ViewModel?.Title ?? defaultTitle;
    public bool IsRenaming => renameEditor.IsEditing;
    public TextBlock HeaderLabel { get; } = new() { Background = Brushes.Transparent };
    public TabItem Tab { get; }
    public TextEditor Sql { get; }
    public VimEditorMode Vim { get; }
    public string SqlText => Sql.Text;
    public int CaretOffset => Sql.CaretOffset;
    public string SelectedText => Sql.SelectedText;
    public TabConnectionState Database { get; }
    public CompletionWindow? Completion { get; set; }
    public int CompletionRequestId { get; set; }
    public QueryResultsPane Results { get; }
    IQueryResultDisplay IQueryExecutionTab.Results => Results;
    public EditorTabViewModel? ViewModel { get; private set; }
    public bool CanSetDefaultTitle => ViewModel is { CustomTitle: null, FilePath: null };
    public Button Execute => commandBar.Execute;
    public void RefreshShortcutLabels(SqlWorkbench.Help.WorkbenchShortcuts shortcuts)
    {
        commandBar.RefreshShortcutLabels(shortcuts);
        Results.RefreshShortcutLabels(shortcuts);
    }
    public MenuItem Format => commandBar.Format;
    public MenuItem RunWithStats => commandBar.RunWithStats;
    public MenuItem RunScript => commandBar.RunScript;
    public Button Explain => commandBar.Explain;
    public Button Cancel => commandBar.Cancel;
    public FluentButton Commit => commandBar.Commit;
    public FluentButton Rollback => commandBar.Rollback;
    public EditorExecutionState ExecutionState => Database.Execution;
    public IQuerySession? Session => ExecutionState.Session;
    public string? ScriptPath => ViewModel?.FilePath;
    public void CancelOperation() => ExecutionState.CancelOperation();

    public void SetDefaultTitle(string title) => ViewModel?.SetDefaultTitle(title);

    public void SetFeedback(string message) => Results.Feedback = message;

    public EditorTab(string sql, string defaultTitle, double fontSize, TabConnectionState database)
    {
        this.defaultTitle = defaultTitle;
        Database = database;
        Results = new QueryResultsPane(ExecutionState) { IsConnected = Database.Current != null };
        Sql = new TextEditor
        {
            Text = sql,
            ShowLineNumbers = true,
            FontFamily = new FontFamily("Consolas"),
            FontSize = fontSize,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        Sql.SetResourceReference(Control.BackgroundProperty, "WorkbenchInput");
        Sql.SetResourceReference(Control.ForegroundProperty, "WorkbenchText");
        Sql.SetResourceReference(TextEditor.LineNumbersForegroundProperty, "WorkbenchMutedText");
        Sql.TextArea.SetResourceReference(TextArea.SelectionBrushProperty, "WorkbenchSelection");
        SetTheme();
        Sql.Options.ConvertTabsToSpaces = true;
        var vimSearch = new TextBlock
        {
            FontFamily = Sql.FontFamily,
            Padding = new Thickness(4, 2, 4, 2),
            Visibility = Visibility.Collapsed
        };
        vimSearch.SetResourceReference(TextBlock.BackgroundProperty, "WorkbenchHeader");
        vimSearch.SetResourceReference(TextBlock.ForegroundProperty, "WorkbenchText");
        var searchHighlight = new VimSearchHighlight(Sql.TextArea.TextView);
        Vim = new VimEditorMode(Sql, commandBar.ShowVimMode, prompt =>
        {
            vimSearch.Text = prompt;
            vimSearch.Visibility = prompt == null ? Visibility.Collapsed : Visibility.Visible;
        }, searchHighlight.SetMatches, text =>
        {
            if (WpfWorkbenchInteraction.TryCopyText(text))
            {
                return true;
            }
            SetFeedback("Could not access the clipboard. Try again.");
            return false;
        }, () =>
        {
            string? text = WpfWorkbenchInteraction.TryReadClipboardText();
            if (text == null)
            {
                SetFeedback("Could not access the clipboard. Try again.");
            }
            return text;
        });
        Sql.TextArea.PreviewTextInput += (_, e) =>
        {
            if (Vim.HandlesTextInput)
            {
                Vim.HandleText(e.Text);
                e.Handled = true;
            }
        };
        var layout = new Grid { Margin = new Thickness(8) };
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star), MinHeight = 110 });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3, GridUnitType.Star), MinHeight = 120 });

        AddRow(commandBar.View, 0);
        var editorPanel = new DockPanel();
        DockPanel.SetDock(vimSearch, Dock.Bottom);
        editorPanel.Children.Add(vimSearch);
        editorPanel.Children.Add(Sql);
        AddRow(editorPanel, 1);
        var splitter = new GridSplitter
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            ResizeDirection = GridResizeDirection.Rows,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            Background = Brushes.Transparent,
            Cursor = Cursors.SizeNS
        };
        splitter.SetResourceReference(Control.ForegroundProperty, "WorkbenchMutedText");
        AutomationProperties.SetName(splitter, "Resize SQL editor and results");
        AddRow(splitter, 2);
        var divider = new Border
        {
            Height = 1,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        divider.SetResourceReference(Border.BackgroundProperty, "WorkbenchBorder");
        AddRow(divider, 2);
        Sql.ToolTip = "Ctrl+Space for SQL completion · Ctrl+mouse wheel or Ctrl+plus/minus to zoom";
        AutomationProperties.SetName(Sql, "SQL editor");
        AddRow(Results, 3);
        Tab = new TabItem { Header = HeaderLabel, Content = layout, Tag = this };
        ExecutionState.Changed += UpdateExecutionPresentation;
        UpdateExecutionPresentation();
        Sql.TextChanged += (_, _) =>
        {
            if (ViewModel is { } viewModel)
            {
                viewModel.UpdateSqlText(Sql.Text);
            }
            else
            {
                UpdateHeader();
            }
        };

        void AddRow(UIElement element, int row)
        {
            Grid.SetRow(element, row);
            layout.Children.Add(element);
        }
    }

    public void SetViewModel(EditorTabViewModel viewModel)
    {
        ViewModel = viewModel;
        viewModel.PropertyChanged += ViewModelPropertyChanged;
        var layout = (Grid)Tab.Content;
        layout.DataContext = viewModel;
        commandBar.Bind();
        BindResultCommands(viewModel);
        ViewModel.Refresh();
    }

    private void ViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(EditorTabViewModel.Title) or nameof(EditorTabViewModel.IsModified) or
            nameof(EditorTabViewModel.FilePath))
        {
            UpdateHeader();
        }
    }

    private void BindResultCommands(EditorTabViewModel viewModel)
    {
        Bind(Results.Export, System.Windows.Controls.Primitives.ButtonBase.CommandProperty, nameof(EditorTabViewModel.ExportCommand));
        Bind(Results.FetchNext, System.Windows.Controls.Primitives.ButtonBase.CommandProperty, nameof(EditorTabViewModel.FetchNextCommand));
        Bind(Results.FetchAll, System.Windows.Controls.Primitives.ButtonBase.CommandProperty, nameof(EditorTabViewModel.FetchAllCommand));

        void Bind(FrameworkElement control, DependencyProperty property, string path) =>
            BindingOperations.SetBinding(control, property, new Binding(path) { Source = viewModel });
    }

    public void SetTheme()
    {
        Completion?.Close();
        Sql.SyntaxHighlighting = SqlHighlighting.Get(Database.Dialect, WorkbenchTheme.IsDark);
    }

    public void InvalidateCompletion()
    {
        Completion?.Close();
        CompletionRequestId++;
    }

    public void Connect(TabConnection connection)
    {
        bool preserveResults = Database.CanKeepResults(connection.Profile);
        Database.Connect(connection);
        InvalidateCompletion();
        SetTheme();
        if (!preserveResults)
        {
            Results.Clear();
        }
        Results.Feedback = "";
        Results.IsConnected = true;
    }

    public void Disconnect()
    {
        Database.Disconnect();
        Results.IsConnected = false;
        InvalidateCompletion();
    }

    public void UpdateControls()
    {
        ViewModel?.Refresh();
        UpdateExecutionPresentation();
    }

    private void UpdateExecutionPresentation()
    {
        commandBar.UpdateExecutionContext(Session, Database.Current, ExecutionState.IsRunning);
        UpdateHeader();
    }

    public void Rename(Action saveWorkspace)
    {
        if (renameEditor.IsEditing)
        {
            return;
        }

        Completion?.Close();
        renameEditor.Begin(Tab, HeaderLabel, Name, name =>
        {
            ViewModel?.SetCustomTitle(name);
            UpdateHeader();
            saveWorkspace();
        }, UpdateHeader, () => Sql.TextArea.Focus());
    }
    private void UpdateHeader()
    {
        HeaderLabel.Text = Name + (IsModified ? " *" : "") + (Session?.HasChanges == true ? " · Commit pending" : "");
        AutomationProperties.SetName(Tab, HeaderLabel.Text);
        string target = Database.Profile is { } profile
            ? $"{profile.Name} · {profile.Target}{(Database.Current == null ? " · Disconnected" : "")}"
            : "Not connected";
        Tab.ToolTip = ScriptPath == null ? target : $"{ScriptPath}\n{target}";
    }

    public void FormatSql()
    {
        if (!Format.IsEnabled)
        {
            return;
        }

        bool hasSelection = Sql.SelectionLength > 0;
        int start = hasSelection ? Sql.SelectionStart : 0;
        int length = hasSelection ? Sql.SelectionLength : Sql.Document.TextLength;
        string original = Sql.Document.GetText(start, length);
        if (string.IsNullOrWhiteSpace(original))
        {
            return;
        }

        try
        {
            string formatted = Database.Dialect.FormatSql(original);
            if (formatted != original)
            {
                int caret = Sql.CaretOffset;
                Sql.Document.Replace(start, length, formatted);
                if (hasSelection)
                {
                    Sql.Select(start, formatted.Length);
                }
                else
                {
                    Sql.CaretOffset = Math.Min(caret, Sql.Document.TextLength);
                }
            }
            Results.Feedback = formatted == original ? "SQL is already formatted." : "SQL formatted.";
        }
        catch (Exception error)
        {
            Results.Feedback = error.Message;
        }
        Sql.Focus();
    }
}
