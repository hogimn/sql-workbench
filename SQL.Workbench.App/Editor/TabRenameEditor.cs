using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace SqlWorkbench.Editor;

internal sealed class TabRenameEditor
{
    private TextBox? inputBox;

    public bool IsEditing => inputBox != null;

    public void Begin(TabItem tab, TextBlock header, string name, Action<string> applyName,
        Action restoreHeader, Action focusEditorAction)
    {
        var input = new TextBox
        {
            Text = name,
            MinWidth = 100,
            MaxWidth = 250,
            Padding = new Thickness(4, 0, 4, 0)
        };
        AutomationProperties.SetName(input, "SQL tab name");
        inputBox = input;
        input.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Escape)
            {
                e.Handled = true;
                Finish(e.Key == Key.Enter, focusEditor: true);
            }
        };
        input.LostKeyboardFocus += (_, _) => Finish(apply: true, focusEditor: false);
        tab.Header = input;
        tab.Dispatcher.InvokeAsync(() =>
        {
            if (inputBox == input)
            {
                input.Focus();
                input.SelectAll();
            }
        }, System.Windows.Threading.DispatcherPriority.Input);

        void Finish(bool apply, bool focusEditor)
        {
            if (inputBox != input)
            {
                return;
            }
            inputBox = null;
            tab.Header = header;
            string newName = input.Text.Trim();
            if (apply && newName.Length > 0 && newName != name)
            {
                applyName(newName);
            }
            else
            {
                restoreHeader();
            }
            if (focusEditor)
            {
                focusEditorAction();
            }
        }
    }
}
