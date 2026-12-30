using System.Windows;

namespace SqlWorkbench;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        WorkbenchTheme.Apply(WorkbenchTheme.WindowsPrefersDarkMode());
        base.OnStartup(e);
    }
}
