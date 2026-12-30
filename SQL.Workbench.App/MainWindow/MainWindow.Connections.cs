using System.Windows.Automation;
using System.Windows.Controls;

namespace SqlWorkbench;

public partial class MainWindow
{
    private void ShowSavedConnections()
    {
        var menu = new ContextMenu
        {
            PlacementTarget = ConnectionPicker,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            DataContext = viewModel
        };
        menu.SetResourceReference(Control.BackgroundProperty, "WorkbenchSurface");
        menu.SetResourceReference(Control.ForegroundProperty, "WorkbenchText");
        foreach (var saved in WorkspaceSession.Profiles.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase))
        {
            var entry = new MenuItem
            {
                Header = new TextBlock { Text = saved.Name },
                IsCheckable = true,
                IsChecked = ActiveEditor?.Database.Profile is { } current &&
                    current.HasSameNameAndCredentialsTarget(saved),
                ToolTip = saved.Target,
                Command = viewModel.ConnectionPicker.SelectConnectionCommand,
                CommandParameter = saved
            };
            AutomationProperties.SetName(entry, saved.Name);
            menu.Items.Add(entry);
        }
        if (WorkspaceSession.Profiles.Count == 0)
        {
            var add = new MenuItem
            {
                Header = "Register a database connection…",
                Command = viewModel.ConnectionPicker.AddConnectionCommand
            };
            menu.Items.Add(add);
        }
        ConnectionPicker.ContextMenu = menu;
        menu.IsOpen = true;
    }

    private void UpdateConnectionControls()
    {
        var editor = ActiveEditor;
        viewModel.ConnectionPicker.UpdateConnectionDisplay(editor?.Database, WorkspaceSession.Profiles);
    }

}
