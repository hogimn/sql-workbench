using System.Diagnostics;
using SqlWorkbench.Connections;
using SqlWorkbench.Workspace;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed class TabConnectionStateTests
{
    [Theory]
    [InlineData(0, 60, false)]
    [InlineData(5, 4, false)]
    [InlineData(5, 5, true)]
    public void IdleTimeoutUsesTheConfiguredDuration(int limit, int elapsedMinutes, bool expected)
    {
        var tab = CreateConnectedTab();

        Assert.Equal(expected, tab.IsIdle(AfterMinutes(elapsedMinutes), limit));
    }

    [Fact]
    public async Task IdleDisconnectWaitsForConnectionExecutionAndMetadata()
    {
        var tab = CreateConnectedTab();
        long now = AfterMinutes(30);
        Assert.NotNull(tab.ReadyConnection);
        tab.IsConnecting = true;
        Assert.Null(tab.ReadyConnection);
        Assert.False(tab.IsIdle(now, 1));
        tab.IsConnecting = false;

        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var operation = tab.Execution.RunAsync(_ => finish.Task);
        Assert.False(tab.CanChangeConnection);
        Assert.Null(tab.ReadyConnection);
        Assert.False(tab.IsIdle(now, 1));
        finish.SetResult();
        await operation;
        Assert.NotNull(tab.ReadyConnection);
        tab.Execution.LastDatabaseActivity = 0;

        tab.MetadataRequests = 1;
        Assert.False(tab.IsIdle(now, 1));
        tab.MetadataRequests = 0;
        Assert.True(tab.IsIdle(now, 1));

        tab.Disconnect();
        Assert.False(tab.IsIdle(now, 1));
    }

    private static TabConnectionState CreateConnectedTab()
    {
        var profile = new Profile("Demo", "localhost", "1521", "FREEPDB1", "demo");
        var tab = new TabConnectionState(profile, new TabConnection(profile, ""));
        tab.Execution.LastDatabaseActivity = 0;
        return tab;
    }

    private static long AfterMinutes(int minutes) => Stopwatch.Frequency * 60 * minutes;
}
