using SqlWorkbench.Mvvm;

namespace SqlWorkbench.Connections;

internal sealed class ConnectionPickerViewModel : ViewModelBase
{
    private bool showConnectButton;
    private bool connectButtonEnabled;
    private string connectButtonLabel = "Connect";
    private string status = "";
    private string label = "Not connected ▾";
    private string automationName = "Current tab connection: Not connected";

    public AsyncRelayCommand ReconnectCommand { get; }
    public AsyncRelayCommand ManageConnectionsCommand { get; }
    public RelayCommand ShowSavedConnectionsCommand { get; }
    public AsyncRelayCommand<Profile> SelectConnectionCommand { get; }
    public AsyncRelayCommand AddConnectionCommand { get; }

    public bool ShowConnectButton { get => showConnectButton; private set => Set(ref showConnectButton, value); }
    public bool ConnectButtonEnabled { get => connectButtonEnabled; private set => Set(ref connectButtonEnabled, value); }
    public string ConnectButtonLabel { get => connectButtonLabel; private set => Set(ref connectButtonLabel, value); }
    public string Status { get => status; private set => Set(ref status, value); }
    public string Label { get => label; private set => Set(ref label, value); }
    public string AutomationName { get => automationName; private set => Set(ref automationName, value); }

    public ConnectionPickerViewModel(IConnectionActions actions)
    {
        ManageConnectionsCommand = new AsyncRelayCommand(actions.OpenConnectionsAsync);
        ShowSavedConnectionsCommand = new RelayCommand(actions.ShowSavedConnections);
        ReconnectCommand = new AsyncRelayCommand(
            actions.ReconnectAsync,
            () => ShowConnectButton && ConnectButtonEnabled);
        SelectConnectionCommand = new AsyncRelayCommand<Profile>(profile =>
            profile == null ? Task.CompletedTask : actions.SelectConnectionAsync(profile));
        AddConnectionCommand = new AsyncRelayCommand(actions.AddConnectionAsync);
    }

    public void UpdateConnectionDisplay(TabConnectionState? database, IReadOnlyList<Profile> savedProfiles)
    {
        Profile? profile = database?.Profile;
        bool disconnected = database is { Current: null };
        bool connecting = database?.IsConnecting == true;
        bool profileIsSaved = profile != null && savedProfiles.Any(saved =>
            saved.HasSameNameAndCredentialsTarget(profile));
        bool canConnect = disconnected && (connecting || profileIsSaved);

        ShowConnectButton = canConnect;
        ConnectButtonEnabled = !connecting;
        ConnectButtonLabel = connecting ? "Connecting…" : "Connect";
        Status = disconnected && profile != null && !canConnect ? "Saved profile unavailable" : "";

        string profileName = profile?.Name ?? "Not connected";
        Label = $"{profileName} ▾";
        AutomationName = $"Current tab connection: {profileName}";
        ReconnectCommand.NotifyCanExecuteChanged();
    }
}
