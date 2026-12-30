using SqlWorkbench.Editor;

namespace SqlWorkbench;

public partial class MainWindow
{
    Task IConnectionActions.OpenConnectionsAsync() => connectionCoordinator.OpenConnectionsAsync();

    void IMainWindowViewActions.OpenWorkspaceMenu(object? target) => OpenWorkspaceMenu(target);
    void IMainWindowViewActions.OpenHistory() => OpenHistory();
    void IMainWindowViewActions.OpenFavorites() => OpenFavorites();
    void IMainWindowViewActions.ToggleTheme() => ToggleTheme();
    void IMainWindowViewActions.SetVimModeEnabled(bool enabled) => SetVimModeEnabled(enabled);
    void IConnectionActions.ShowSavedConnections() => ShowSavedConnections();
    Task IConnectionActions.ReconnectAsync() => connectionCoordinator.ReconnectActiveTabAsync();

    Task IConnectionActions.SelectConnectionAsync(Profile profile) => connectionCoordinator.SelectConnectionAsync(profile);

    Task IConnectionActions.AddConnectionAsync() => connectionCoordinator.AddConnectionAsync();

}
