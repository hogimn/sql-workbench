using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using SqlWorkbench.Help;
using FluentButton = Wpf.Ui.Controls.Button;

namespace SqlWorkbench.Editor;

internal sealed class EditorTabCommandBar
{
    private readonly FluentButton runOptions = new()
    {
        Content = "▾",
        ToolTip = "SQL actions",
        Padding = new Thickness(9, 6, 9, 6)
    };
    private readonly TextBlock transactionStatus = new()
    {
        FontWeight = FontWeights.SemiBold,
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis
    };
    private readonly TextBlock vimMode = new()
    {
        Margin = new Thickness(8, 0, 0, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Visibility = Visibility.Collapsed
    };
    private readonly Border transactionBadge = new()
    {
        Padding = new Thickness(8, 4, 8, 4),
        Width = 176,
        CornerRadius = new CornerRadius(4),
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(6, 0, 0, 0)
    };

    public WrapPanel View { get; }
    public Button Execute { get; } = new FluentButton
    {
        Content = "Run",
        ToolTip = "Run the selected statement or the statement at the caret (Ctrl+Enter)",
        Icon = new Wpf.Ui.Controls.SymbolIcon(Wpf.Ui.Controls.SymbolRegular.Play24),
        Appearance = Wpf.Ui.Controls.ControlAppearance.Primary
    };
    public MenuItem Format { get; } = new() { Header = "Format SQL", InputGestureText = "Ctrl+Shift+F" };
    public MenuItem RunWithStats { get; } = new()
    {
        Header = "Run with stats",
        InputGestureText = "Ctrl+Shift+Enter",
        ToolTip = "Fetch all rows from one SELECT and show the actual execution plan"
    };
    public MenuItem RunScript { get; } = new() { Header = "Run script", InputGestureText = "Alt+X" };
    public Button Explain { get; } = new FluentButton { Content = "Explain plan", ToolTip = "Estimated execution plan (F7)" };
    public Button Cancel { get; } = new FluentButton { Content = "Cancel", ToolTip = "Cancel the current operation (Esc)" };
    public FluentButton Commit { get; } = new() { Content = "Commit" };
    public FluentButton Rollback { get; } = new() { Content = "Rollback" };

    public EditorTabCommandBar() => View = CreateView();

    public void RefreshShortcutLabels(WorkbenchShortcuts shortcuts)
    {
        Execute.ToolTip = $"Run the selected statement or the statement at the caret ({shortcuts.Display(ShortcutAction.Run)})";
        Explain.ToolTip = $"Estimated execution plan ({shortcuts.Display(ShortcutAction.Explain)})";
        Format.InputGestureText = shortcuts.Display(ShortcutAction.Format);
        RunWithStats.InputGestureText = shortcuts.Display(ShortcutAction.RunWithStats);
        RunScript.InputGestureText = shortcuts.Display(ShortcutAction.RunScript);
    }

    public void ShowVimMode(string? mode)
    {
        vimMode.Text = mode;
        vimMode.Visibility = mode == null ? Visibility.Collapsed : Visibility.Visible;
    }

    public void Bind()
    {
        Bind(Execute, ButtonBase.CommandProperty, nameof(EditorTabViewModel.RunCommand));
        Bind(RunWithStats, MenuItem.CommandProperty, nameof(EditorTabViewModel.RunWithStatsCommand));
        Bind(RunScript, MenuItem.CommandProperty, nameof(EditorTabViewModel.RunScriptCommand));
        Bind(runOptions, UIElement.IsEnabledProperty, nameof(EditorTabViewModel.CanEdit));
        Bind(Format, MenuItem.CommandProperty, nameof(EditorTabViewModel.FormatCommand));
        Bind(Explain, ButtonBase.CommandProperty, nameof(EditorTabViewModel.ExplainCommand));
        Bind(Cancel, ButtonBase.CommandProperty, nameof(EditorTabViewModel.CancelCommand));
        Bind(Cancel, UIElement.VisibilityProperty, nameof(EditorTabViewModel.IsRunning), new BooleanToVisibilityConverter());
        Bind(Commit, ButtonBase.CommandProperty, nameof(EditorTabViewModel.CommitCommand));
        Bind(Rollback, ButtonBase.CommandProperty, nameof(EditorTabViewModel.RollbackCommand));
    }

    public void UpdateExecutionContext(IQuerySession? session, TabConnection? connection, bool isRunning)
    {
        bool hasPendingChanges = session?.HasChanges == true;
        int pendingStatements = session?.PendingStatements ?? 0;
        transactionStatus.Text = (hasPendingChanges, connection, isRunning) switch
        {
            (true, _, _) => $"Commit pending · {pendingStatements:N0} {(pendingStatements == 1 ? "statement" : "statements")}",
            (_, null, _) => "Disconnected",
            (_, _, true) => "Running",
            _ => "No pending changes"
        };
        transactionBadge.ToolTip = hasPendingChanges
            ? $"{session!.PendingAffectedRows:N0} affected rows across pending statements\n{transactionStatus.Text}"
            : null;
        transactionStatus.SetResourceReference(TextBlock.ForegroundProperty,
            hasPendingChanges ? "WorkbenchText" : "WorkbenchMutedText");
        transactionBadge.SetResourceReference(Border.BackgroundProperty,
            hasPendingChanges ? "WorkbenchSelection" : "WorkbenchHeader");
        Commit.Appearance = Rollback.Appearance = hasPendingChanges
            ? Wpf.Ui.Controls.ControlAppearance.Primary
            : Wpf.Ui.Controls.ControlAppearance.Secondary;
    }

    private WrapPanel CreateView()
    {
        var commandBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        var runGroup = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 4) };
        Execute.Margin = new Thickness(0, 0, 2, 0);
        runOptions.Margin = new Thickness(0);
        AutomationProperties.SetName(runOptions, "SQL actions");
        var executionMenu = new ContextMenu { PlacementTarget = runOptions, Placement = PlacementMode.Bottom };
        executionMenu.SetResourceReference(Control.BackgroundProperty, "WorkbenchSurface");
        executionMenu.SetResourceReference(Control.ForegroundProperty, "WorkbenchText");
        executionMenu.Items.Add(RunScript);
        executionMenu.Items.Add(RunWithStats);
        executionMenu.Items.Add(new Separator());
        executionMenu.Items.Add(Format);
        runOptions.ContextMenu = executionMenu;
        runOptions.Click += (_, _) =>
        {
            executionMenu.DataContext = runOptions.DataContext;
            executionMenu.IsOpen = true;
        };
        runGroup.Children.Add(Execute);
        runGroup.Children.Add(runOptions);
        runGroup.Children.Add(Cancel);
        Cancel.Margin = new Thickness(6, 0, 0, 0);

        var transaction = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 4),
            VerticalAlignment = VerticalAlignment.Center
        };
        Explain.Margin = new Thickness(0, 0, 10, 0);
        Commit.Margin = new Thickness(0, 0, 4, 0);
        Rollback.Margin = new Thickness(0);
        transaction.Children.Add(Explain);
        transaction.Children.Add(Commit);
        transaction.Children.Add(Rollback);
        transactionBadge.Child = transactionStatus;
        AutomationProperties.SetLiveSetting(transactionStatus, AutomationLiveSetting.Polite);
        transaction.Children.Add(transactionBadge);
        vimMode.SetResourceReference(TextBlock.ForegroundProperty, "WorkbenchMutedText");
        transaction.Children.Add(vimMode);
        commandBar.Children.Add(runGroup);
        commandBar.Children.Add(transaction);
        return commandBar;
    }

    private static void Bind(FrameworkElement control, DependencyProperty property, string path,
        IValueConverter? converter = null) =>
        BindingOperations.SetBinding(control, property, new Binding(path) { Converter = converter });
}
