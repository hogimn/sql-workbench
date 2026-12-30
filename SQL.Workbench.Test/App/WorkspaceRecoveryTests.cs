using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using ICSharpCode.AvalonEdit;
using SqlWorkbench.Workspace;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed partial class WorkbenchSmokeTests
{
    [Fact]
    public Task FailedWorkspaceSaveLeavesTheEditorOpenForRetry() => RunOnUiAsync(() =>
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.SaveRetry.");
        string path = Path.Combine(directory.FullName, "workspace.json");
        var window = new MainWindow(path) { ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
        bool closed = false;
        window.Closed += (_, _) => closed = true;
        try
        {
            window.Show();
            var editor = SelectedEditor(window);
            editor.Text = "SELECT 42 FROM dual";
            Directory.CreateDirectory(path);

            window.Close();
            Assert.False(closed);
            Assert.Equal("SELECT 42 FROM dual", editor.Text);
            var status = Assert.IsType<TextBlock>(window.FindName("Status"));
            Assert.StartsWith("Could not save the workspace.", status.Text, StringComparison.Ordinal);

            Directory.Delete(path);
            window.Close();
            Assert.True(closed);
            Assert.Equal("SELECT 42 FROM dual", Assert.Single(new WorkspaceStore(path).Load().Documents!).Text);
        }
        finally
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path);
            }
            if (!closed)
            {
                window.Close();
            }
            directory.Delete(recursive: true);
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task RecoveryCancelKeepsTheDraftAndNoClosesWithoutOverwriting() => RunOnUiAsync(async () =>
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.Recovery.");
        try
        {
            string path = Path.Combine(directory.FullName, "workspace.json");
            var first = new MainWindow(path) { ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
            var stale = new MainWindow(path) { ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
            bool firstSaved = false;
            bool closed = false;
            stale.Closed += (_, _) => closed = true;
            try
            {
                first.Show();
                stale.Show();
                var current = SelectedEditor(first);
                var draft = SelectedEditor(stale);
                current.Text = "SELECT 'saved' FROM dual";
                draft.Text = "SELECT 'draft' FROM dual";
                first.Close();
                firstSaved = true;

                await CloseViaRecoveryAsync(stale, MessageBoxResult.Cancel);
                Assert.False(closed);
                Assert.Equal("SELECT 'draft' FROM dual", draft.Text);

                await CloseViaRecoveryAsync(stale, MessageBoxResult.No);
                Assert.True(closed);
                var saved = new WorkspaceStore(path).Load();
                Assert.Equal("SELECT 'saved' FROM dual", Assert.Single(saved.Documents!).Text);
                Assert.Single(directory.GetFiles());
            }
            finally
            {
                if (!firstSaved)
                {
                    stale.Close();
                }
                else if (!closed)
                {
                    await CloseViaRecoveryAsync(stale, MessageBoxResult.No);
                }
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    });

    private static TextEditor SelectedEditor(MainWindow window)
    {
        var tabs = Assert.IsType<TabControl>(window.FindName("Tabs"));
        return Assert.Single(Descendants(Assert.IsType<DependencyObject>(tabs.SelectedContent, exactMatch: false)).OfType<TextEditor>());
    }

    private static async Task CloseViaRecoveryAsync(Window window, MessageBoxResult response)
    {
        nint owner = new WindowInteropHelper(window).Handle;
        uint thread = GetCurrentThreadId();
        var choose = Task.Run(async () =>
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (true)
            {
                bool sent = false;
                var title = new char[64];
                EnumThreadWindows(thread, (handle, _) =>
                {
                    const uint getOwner = 4;
                    const uint command = 0x0111;
                    if (GetWindow(handle, getOwner) != owner)
                    {
                        return true;
                    }
                    int titleLength = GetWindowText(handle, title, title.Length);
                    if (!title.AsSpan(0, titleLength).SequenceEqual("Workspace recovery"))
                    {
                        return true;
                    }

                    sent = PostMessage(handle, command, (nint)response, 0);
                    return !sent;
                }, 0);
                if (sent)
                {
                    return;
                }
                await Task.Delay(30, timeout.Token);
            }
        });

        window.Close();
        await choose;
    }

    private delegate bool WindowCallback(nint handle, nint parameter);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumThreadWindows(uint thread, WindowCallback callback, nint parameter);

    [LibraryImport("user32.dll")]
    private static partial nint GetWindow(nint handle, uint command);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetWindowText(nint handle, [Out] char[] title, int capacity);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(nint handle, uint message, nint parameter, nint data);
}
