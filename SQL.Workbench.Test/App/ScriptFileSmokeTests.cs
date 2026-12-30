using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using SqlWorkbench;
using SqlWorkbench.Editor;
using SqlWorkbench.ViewModels;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed partial class WorkbenchSmokeTests
{
    [Fact]
    public Task ScriptFileWorkflowOpensOnceAndSavesEditsBackToTheFile() => RunOnUiAsync(() =>
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.ScriptFile.");
        string scriptPath = Path.Combine(directory.FullName, "report.sql");
        string workspacePath = Path.Combine(directory.FullName, "workspace.json");
        File.WriteAllText(scriptPath, "SELECT 1");
        var window = new MainWindow(workspacePath) { ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
        try
        {
            OpenScriptFile(window, scriptPath);
            OpenScriptFile(window, scriptPath);

            var tabs = Assert.IsType<TabControl>(window.FindName("Tabs"));
            Assert.Equal(2, tabs.Items.Count);
            var editor = Assert.IsType<EditorTab>(Assert.IsType<TabItem>(tabs.SelectedItem).Tag);
            Assert.Equal("SELECT 1", editor.Sql.Text);
            Assert.Equal(scriptPath, editor.ViewModel!.FilePath);

            editor.Sql.Text = "SELECT 2";
            Assert.True(SaveScript(window, editor, saveAs: false));

            Assert.Equal("SELECT 2", File.ReadAllText(scriptPath));
            Assert.False(editor.ViewModel.IsModified);
            Assert.Equal("Saved report.sql.", Assert.IsType<TextBlock>(window.FindName("Status")).Text);
            Assert.Empty(Directory.GetFiles(directory.FullName, ".sql-workbench-*.tmp"));
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task ScriptFileSaveRejectsASecondTabForTheSamePath() => RunOnUiAsync(() =>
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.ScriptDuplicate.");
        string scriptPath = Path.Combine(directory.FullName, "report.sql");
        string workspacePath = Path.Combine(directory.FullName, "workspace.json");
        File.WriteAllText(scriptPath, "SELECT 1");
        var window = new MainWindow(workspacePath) { ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
        try
        {
            OpenScriptFile(window, scriptPath);
            typeof(MainWindow).GetMethod("AddTab", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(window, ["", null, true]);
            var tabs = Assert.IsType<TabControl>(window.FindName("Tabs"));
            var editor = Assert.IsType<EditorTab>(Assert.IsType<TabItem>(tabs.SelectedItem).Tag);
            editor.ViewModel!.SetScriptFile(scriptPath, File.GetLastWriteTimeUtc(scriptPath), "SELECT 3");

            Assert.False(SaveScript(window, editor, saveAs: false));
            Assert.Equal("That file is already open in another tab.", Assert.IsType<TextBlock>(window.FindName("Status")).Text);
            Assert.Equal("SELECT 1", File.ReadAllText(scriptPath));
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task ScriptFileSaveAsksBeforeReplacingExternalChanges() => RunOnUiAsync(async () =>
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.ScriptConflict.");
        string scriptPath = Path.Combine(directory.FullName, "report.sql");
        string workspacePath = Path.Combine(directory.FullName, "workspace.json");
        File.WriteAllText(scriptPath, "SELECT 1");
        var window = new MainWindow(workspacePath) { ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
        try
        {
            OpenScriptFile(window, scriptPath);
            var editor = Assert.IsType<EditorTab>(Assert.IsType<TabItem>(
                Assert.IsType<TabControl>(window.FindName("Tabs")).SelectedItem).Tag);
            editor.Sql.Text = "SELECT 2";
            File.WriteAllText(scriptPath, "SELECT external");
            File.SetLastWriteTimeUtc(scriptPath, DateTime.UtcNow.AddMinutes(1));

            var cancelMessage = RespondToOwnedMessageBoxAsync(window, "File changed on disk", MessageBoxResult.Cancel);
            Assert.False(SaveScript(window, editor, saveAs: false));
            await cancelMessage;
            Assert.Equal("SELECT external", File.ReadAllText(scriptPath));

            var acceptMessage = RespondToOwnedMessageBoxAsync(window, "File changed on disk", MessageBoxResult.OK);
            Assert.True(SaveScript(window, editor, saveAs: false));
            await acceptMessage;
            Assert.Equal("SELECT 2", File.ReadAllText(scriptPath));
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    });

    private static void OpenScriptFile(MainWindow window, string path) =>
        Assert.IsType<MainWindowViewModel>(window.DataContext).EditorTabs.OpenScriptFile(path);

    private static bool SaveScript(MainWindow window, EditorTab editor, bool saveAs) =>
        Assert.IsType<MainWindowViewModel>(window.DataContext).EditorTabs.SaveScriptForTab(editor.ViewModel!, saveAs);
}
