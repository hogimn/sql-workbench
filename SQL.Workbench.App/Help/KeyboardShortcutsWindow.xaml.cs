using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Wpf.Ui.Controls;

namespace SqlWorkbench.Help;

internal sealed partial class KeyboardShortcutsWindow : FluentWindow
{
    private readonly KeyboardShortcutsViewModel viewModel;

    public KeyboardShortcutsWindow(WorkbenchShortcuts bindings)
    {
        InitializeComponent();
        viewModel = new KeyboardShortcutsViewModel(bindings);
        DataContext = viewModel;
        viewModel.CloseRequested += accepted => DialogResult = accepted;
        ContentRendered += (_, _) => filter.Focus();
    }

    private void CloseShortcuts(object sender, ExecutedRoutedEventArgs e) => Close();

    private void ShortcutCellClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2 || sender is not FrameworkElement { DataContext: ShortcutEntry entry })
        {
            return;
        }

        e.Handled = true;
        shortcuts.SelectedItem = entry;
        BeginSelectedShortcutEdit();
    }

    private void BeginSelectedShortcutEdit()
    {
        if (!viewModel.BeginSelectedShortcutEdit() || viewModel.SelectedEntry is not { } entry)
        {
            return;
        }

        shortcuts.Focus();
        shortcuts.CurrentCell = new DataGridCellInfo(entry, shortcutColumn);
    }

    private void HandleShortcutWindowKey(object sender, KeyEventArgs e)
    {
        if (viewModel.IsEditing && shortcuts.IsKeyboardFocusWithin)
        {
            e.Handled = viewModel.CaptureShortcut(
                WorkbenchShortcuts.EffectiveKey(e), Keyboard.Modifiers, e.IsRepeat);
        }
        else if (e.Key == Key.F2 && Keyboard.Modifiers == ModifierKeys.None &&
            shortcuts.IsKeyboardFocusWithin && viewModel.SelectedEntry != null)
        {
            e.Handled = true;
            BeginSelectedShortcutEdit();
        }
        else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            filter.Focus();
            filter.SelectAll();
        }
        else if (e.Key == Key.Down && Keyboard.Modifiers == ModifierKeys.None &&
            filter.IsKeyboardFocusWithin && shortcuts.HasItems)
        {
            e.Handled = true;
            var entry = (ShortcutEntry)shortcuts.Items[0];
            viewModel.SelectedEntry = entry;
            shortcuts.Focus();
            shortcuts.CurrentCell = new DataGridCellInfo(entry, shortcutColumn);
        }
    }
}
