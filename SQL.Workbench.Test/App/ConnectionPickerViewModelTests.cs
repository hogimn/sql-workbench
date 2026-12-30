using SqlWorkbench.Connections;
using SqlWorkbench.Workspace;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed class ConnectionPickerViewModelTests
{
    [Fact]
    public void UpdateConnectionDisplayShowsDefaultStateWhenNoTabIsSelected()
    {
        var viewModel = CreateViewModel();

        viewModel.UpdateConnectionDisplay(null, []);

        Assert.Equal("Not connected ▾", viewModel.Label);
        Assert.Equal("Current tab connection: Not connected", viewModel.AutomationName);
        Assert.Equal("Choose a saved database connection", viewModel.ToolTip);
        Assert.False(viewModel.ShowConnectButton);
        Assert.True(viewModel.ConnectButtonEnabled);
        Assert.False(viewModel.ReconnectCommand.CanExecute(null));
    }

    [Fact]
    public void UpdateConnectionDisplayAllowsReconnectForSavedDisconnectedProfile()
    {
        var viewModel = CreateViewModel();
        var profile = CreateProfile();
        var database = new TabConnectionState(profile, null);

        viewModel.UpdateConnectionDisplay(database, [profile]);

        Assert.Equal("Saved ▾", viewModel.Label);
        Assert.Equal("Current tab connection: Saved", viewModel.AutomationName);
        Assert.Equal(profile.Target, viewModel.ToolTip);
        Assert.True(viewModel.ShowConnectButton);
        Assert.True(viewModel.ReconnectCommand.CanExecute(null));
    }

    [Fact]
    public void UpdateConnectionDisplayDisablesReconnectWhileConnecting()
    {
        var viewModel = CreateViewModel();
        var profile = CreateProfile();
        var database = new TabConnectionState(profile, null) { IsConnecting = true };

        viewModel.UpdateConnectionDisplay(database, [profile]);

        Assert.True(viewModel.ShowConnectButton);
        Assert.False(viewModel.ConnectButtonEnabled);
        Assert.Equal("Connecting…", viewModel.ConnectButtonLabel);
        Assert.False(viewModel.ReconnectCommand.CanExecute(null));
    }

    [Fact]
    public void UpdateConnectionDisplayExplainsWhenDisconnectedProfileIsUnavailable()
    {
        var viewModel = CreateViewModel();

        viewModel.UpdateConnectionDisplay(new TabConnectionState(CreateProfile(), null), []);

        Assert.False(viewModel.ShowConnectButton);
        Assert.Equal("Saved profile unavailable", viewModel.Status);
        Assert.False(viewModel.ReconnectCommand.CanExecute(null));
    }

    [Fact]
    public async Task CommandsCallConnectionActions()
    {
        var actions = new FakeConnectionActions();
        var viewModel = new ConnectionPickerViewModel(actions);
        var profile = CreateProfile();
        viewModel.UpdateConnectionDisplay(new TabConnectionState(profile, null), [profile]);

        await viewModel.ManageConnectionsCommand.ExecuteAsync();
        await viewModel.SelectConnectionCommand.ExecuteAsync(profile);
        await viewModel.AddConnectionCommand.ExecuteAsync();
        await viewModel.ReconnectCommand.ExecuteAsync();
        viewModel.ShowSavedConnectionsCommand.Execute(null);

        Assert.Same(profile, actions.SelectedProfile);
        Assert.Equal(1, actions.ManageConnectionsCalls);
        Assert.Equal(1, actions.AddCalls);
        Assert.Equal(1, actions.ReconnectCalls);
        Assert.Equal(1, actions.ShowSavedConnectionsCalls);
    }

    private static ConnectionPickerViewModel CreateViewModel() =>
        new(new FakeConnectionActions());

    private static Profile CreateProfile() =>
        new("Saved", "localhost", "1521", "FREEPDB1", "demo");

    private sealed class FakeConnectionActions : IConnectionActions
    {
        public Profile? SelectedProfile { get; private set; }
        public int ManageConnectionsCalls { get; private set; }
        public int AddCalls { get; private set; }
        public int ReconnectCalls { get; private set; }
        public int ShowSavedConnectionsCalls { get; private set; }

        public Task OpenConnectionsAsync()
        {
            ManageConnectionsCalls++;
            return Task.CompletedTask;
        }

        public void ShowSavedConnections() => ShowSavedConnectionsCalls++;

        public Task ReconnectAsync()
        {
            ReconnectCalls++;
            return Task.CompletedTask;
        }

        public Task SelectConnectionAsync(Profile profile)
        {
            SelectedProfile = profile;
            return Task.CompletedTask;
        }

        public Task AddConnectionAsync()
        {
            AddCalls++;
            return Task.CompletedTask;
        }
    }
}
