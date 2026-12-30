using SqlWorkbench.Editor;
using SqlWorkbench.Explorer;
using SqlWorkbench.Mvvm;

namespace SqlWorkbench.ViewModels;

internal sealed class MainWindowViewModel : ViewModelBase
{
    private string status = "Open Connections to set up a database.";
    private string themeMenuLabel = "Dark mode";

    public RelayCommand<object> OpenWorkspaceMenuCommand { get; }
    public RelayCommand OpenHistoryCommand { get; }
    public RelayCommand OpenFavoritesCommand { get; }
    public RelayCommand ToggleThemeCommand { get; }
    public EditorTabsViewModel EditorTabs { get; }
    public ExplorerViewModel Explorer { get; } = new();
    public ConnectionPickerViewModel ConnectionPicker { get; }
    public string Status { get => status; set => Set(ref status, value); }
    public string ThemeMenuLabel { get => themeMenuLabel; private set => Set(ref themeMenuLabel, value); }

    public MainWindowViewModel(
        IMainWindowViewActions mainWindowViewActions,
        IConnectionActions connectionActions,
        IEditorTabViewHost editorTabViewHost,
        ScriptDocumentService scriptDocuments)
    {
        ConnectionPicker = new ConnectionPickerViewModel(connectionActions);
        EditorTabs = new EditorTabsViewModel(editorTabViewHost, scriptDocuments, message => Status = message);
        OpenWorkspaceMenuCommand = new RelayCommand<object>(mainWindowViewActions.OpenWorkspaceMenu);
        OpenHistoryCommand = new RelayCommand(mainWindowViewActions.OpenHistory);
        OpenFavoritesCommand = new RelayCommand(mainWindowViewActions.OpenFavorites);
        ToggleThemeCommand = new RelayCommand(mainWindowViewActions.ToggleTheme);
    }

    public void ShowTheme(bool isDark) => ThemeMenuLabel = isDark ? "Light mode" : "Dark mode";
}
