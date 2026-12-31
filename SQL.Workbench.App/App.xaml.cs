using System.Diagnostics;
using System.Windows;
using Velopack;
using Velopack.Sources;

namespace SqlWorkbench;

internal static class Program
{
    [STAThread]
    public static void Main()
    {
        VelopackApp.Build().SetAutoApplyOnStartup(true).Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        WorkbenchTheme.Apply(WorkbenchTheme.WindowsPrefersDarkMode());
        base.OnStartup(e);
        _ = DownloadUpdateAsync();
    }

    private static async Task DownloadUpdateAsync()
    {
        try
        {
            var source = new GithubSource("https://github.com/hogimn/sql-workbench", null, false);
            var updates = new UpdateManager(source);
            if (!updates.IsInstalled)
                return;

            var update = await updates.CheckForUpdatesAsync().ConfigureAwait(false);
            if (update != null)
                await updates.DownloadUpdatesAsync(update).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            Trace.TraceWarning("Could not check for or download SQL Workbench updates: {0}", error.Message);
        }
    }
}
