namespace SqlWorkbench.Connections;

internal interface IConnectionActions
{
    Task OpenConnectionsAsync();
    void ShowSavedConnections();
    Task ReconnectAsync();
    Task SelectConnectionAsync(Profile profile);
    Task AddConnectionAsync();
}
