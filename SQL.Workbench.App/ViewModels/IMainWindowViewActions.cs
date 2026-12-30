namespace SqlWorkbench.ViewModels;

internal interface IMainWindowViewActions
{
    void OpenWorkspaceMenu(object? target);
    void OpenHistory();
    void OpenFavorites();
    void ToggleTheme();
    void SetVimModeEnabled(bool enabled);
}
