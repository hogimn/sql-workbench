using System.Collections.ObjectModel;
using System.IO;
using SqlWorkbench.Mvvm;

namespace SqlWorkbench.Editor;

internal sealed class EditorTabsViewModel : ViewModelBase
{
    private readonly IEditorTabViewHost viewHost;
    private readonly ScriptDocumentService scriptDocuments;
    private readonly Action<string> reportStatus;
    private EditorTabViewModel? selectedTab;

    public ObservableCollection<EditorTabViewModel> Tabs { get; } = [];
    public EditorTabViewModel? SelectedTab
    {
        get => selectedTab;
        set
        {
            if (value == null || Tabs.Contains(value))
            {
                if (Set(ref selectedTab, value))
                {
                    RefreshCommands();
                }
            }
        }
    }

    public RelayCommand OpenScriptCommand { get; }
    public RelayCommand SaveScriptCommand { get; }
    public RelayCommand NewTabCommand { get; }
    public AsyncRelayCommand CloseTabCommand { get; }
    public RelayCommand<EditorTabViewModel> RenameTabCommand { get; }
    public AsyncRelayCommand<EditorTabViewModel> CloseEditorTabCommand { get; }
    public AsyncRelayCommand<EditorTabViewModel> CloseOtherTabsCommand { get; }
    public AsyncRelayCommand CloseAllTabsCommand { get; }

    public EditorTabsViewModel(
        IEditorTabViewHost viewHost,
        ScriptDocumentService scriptDocuments,
        Action<string> reportStatus)
    {
        this.viewHost = viewHost;
        this.scriptDocuments = scriptDocuments;
        this.reportStatus = reportStatus;
        OpenScriptCommand = new RelayCommand(OpenScripts);
        SaveScriptCommand = new RelayCommand(SaveSelectedScript, () => SelectedTab != null);
        NewTabCommand = new RelayCommand(() => AddTab());
        CloseTabCommand = new AsyncRelayCommand(() => CloseTabAsync(SelectedTab), () => SelectedTab != null);
        RenameTabCommand = new RelayCommand<EditorTabViewModel>(viewHost.RenameTab, IsOpenTab);
        CloseEditorTabCommand = new AsyncRelayCommand<EditorTabViewModel>(CloseTabAsync, IsOpenTab);
        CloseOtherTabsCommand = new AsyncRelayCommand<EditorTabViewModel>(CloseOtherTabsAsync,
            tab => tab != null && Tabs.Count > 1 && Tabs.Contains(tab));
        CloseAllTabsCommand = new AsyncRelayCommand(CloseAllTabsAsync, () => Tabs.Count > 0);
    }

    public EditorTabViewModel AddTab(string sql = "", Profile? profile = null, bool inheritConnection = true)
    {
        EditorTabViewModel tab = viewHost.CreateEditorTab(sql, profile, inheritConnection);
        Tabs.Add(tab);
        SelectedTab = tab;
        RefreshCommands();
        return tab;
    }

    public void SelectTab(EditorTabViewModel? tab) => SelectedTab = tab;

    public void OpenScriptFile(string path)
    {
        EditorTabViewModel? existing = Tabs.FirstOrDefault(tab =>
            string.Equals(tab.FilePath, path, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            SelectedTab = existing;
            viewHost.FocusEditor(existing);
            return;
        }

        OpenedScriptFile file = SqlScriptFileStore.Read(path);
        EditorTabViewModel tab = AddTab(file.Text);
        tab.SetScriptFile(path, file.LastWriteTimeUtc, file.Text);
        viewHost.FocusEditor(tab);
    }

    public bool SaveScriptForTab(EditorTabViewModel tab, bool saveAs = false)
    {
        if (!Tabs.Contains(tab))
        {
            return false;
        }

        ScriptSaveResult result = scriptDocuments.Save(tab, Tabs, saveAs);
        if (!result.Succeeded)
        {
            if (result.Message != null)
            {
                reportStatus(result.Message);
            }
            return false;
        }

        reportStatus($"Saved {Path.GetFileName(tab.FilePath)}.");
        viewHost.SaveWorkspace();
        return true;
    }

    public async Task CloseTabAsync(EditorTabViewModel? tab)
    {
        if (tab != null)
        {
            await CloseTabsAsync([tab]);
        }
    }

    private async Task CloseOtherTabsAsync(EditorTabViewModel? keep)
    {
        if (keep == null || !Tabs.Contains(keep))
        {
            return;
        }

        EditorTabViewModel[] otherTabs = [.. Tabs.Where(tab => tab != keep)];
        await CloseTabsAsync(otherTabs, keep);
    }

    private Task CloseAllTabsAsync() => CloseTabsAsync([.. Tabs]);

    private async Task CloseTabsAsync(EditorTabViewModel[] tabs, EditorTabViewModel? keep = null)
    {
        if (tabs.Length == 0)
        {
            return;
        }

        IReadOnlyList<EditorTabViewModel> closedTabs = await viewHost.CloseTabsAsync(tabs, keep);
        foreach (EditorTabViewModel tab in closedTabs)
        {
            Tabs.Remove(tab);
        }
        RefreshCommands();

        if (closedTabs.Count > 0)
        {
            viewHost.SaveWorkspace();
        }

        if (keep != null && Tabs.Contains(keep))
        {
            SelectedTab = keep;
        }
        else if (SelectedTab != null && !Tabs.Contains(SelectedTab))
        {
            SelectedTab = Tabs.LastOrDefault();
        }
    }

    private bool IsOpenTab(EditorTabViewModel? tab) => tab != null && Tabs.Contains(tab);

    private void SaveSelectedScript()
    {
        if (SelectedTab is { } tab)
        {
            SaveScriptForTab(tab);
        }
    }

    private void OpenScripts()
    {
        foreach (string path in scriptDocuments.ChooseScriptsToOpen())
        {
            try
            {
                OpenScriptFile(path);
            }
            catch (Exception error)
            {
                reportStatus($"Could not open {Path.GetFileName(path)}. {error.Message}");
            }
        }
    }

    private void RefreshCommands()
    {
        CloseTabCommand.NotifyCanExecuteChanged();
        RenameTabCommand.NotifyCanExecuteChanged();
        CloseEditorTabCommand.NotifyCanExecuteChanged();
        CloseOtherTabsCommand.NotifyCanExecuteChanged();
        CloseAllTabsCommand.NotifyCanExecuteChanged();
        SaveScriptCommand.NotifyCanExecuteChanged();
    }
}
