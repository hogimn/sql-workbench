using System.IO;
using System.Windows;
using SqlWorkbench.DatabaseProviders;

namespace SqlWorkbench.Connections;

internal sealed class ConnectionAliasViewModel : ViewModelBase
{
    private readonly IWorkbenchInteraction interaction;
    private IDatabaseProvider provider = DatabaseProviderCatalog.Default;
    private string aliasDirectory = "";
    private string connectionAlias = "";
    private string aliasListStatus = "";
    private bool useAlias;
    private bool isAliasListOpen;
    private bool isLoadingProfile;
    private int aliasRequestId;
    private string? currentDefaultDirectory;

    public string? DefaultDirectory => currentDefaultDirectory;
    public IReadOnlyList<string> ConnectionAliases { get; private set; } = [];
    public bool HasAliases => provider.ConnectionFields.Aliases != null;
    public string DirectModeLabel => provider.ConnectionFields.DirectModeLabel;
    public string AliasModeLabel => provider.ConnectionFields.Aliases?.ModeLabel ?? "Connection alias";
    public string ConnectionAliasLabel => provider.ConnectionFields.Aliases?.NameLabel ?? "Connection alias";
    public string AliasDirectoryLabel => provider.ConnectionFields.Aliases?.DirectoryLabel ?? "Connection settings folder";
    public string? AliasDirectoryToolTip => provider.ConnectionFields.Aliases?.DirectoryToolTip;
    public string AliasBrowseTitle => provider.ConnectionFields.Aliases?.BrowseTitle ?? "Choose file…";
    public string AliasListStatus { get => aliasListStatus; private set => Set(ref aliasListStatus, value); }
    public string ConnectionAlias { get => connectionAlias; set => Set(ref connectionAlias, value); }
    public string AliasDirectory
    {
        get => aliasDirectory;
        set
        {
            if (Set(ref aliasDirectory, value) && !isLoadingProfile && UseAlias)
            {
                _ = RefreshAliasesAsync();
            }
        }
    }
    public bool UseAlias
    {
        get => useAlias;
        set
        {
            if (Set(ref useAlias, value))
            {
                Raise(nameof(IsDirectMode));
                if (value && !isLoadingProfile)
                {
                    _ = RefreshAliasesAsync();
                }
            }
        }
    }
    public bool IsDirectMode { get => !UseAlias; set => UseAlias = !value; }
    public bool IsAliasListOpen { get => isAliasListOpen; set => Set(ref isAliasListOpen, value); }
    public RelayCommand BrowseAliasCommand { get; }

    public ConnectionAliasViewModel(IWorkbenchInteraction interaction, string? defaultDirectory)
    {
        this.interaction = interaction;
        currentDefaultDirectory = defaultDirectory;
        BrowseAliasCommand = new RelayCommand(BrowseAliasFile);
    }

    public void Load(IDatabaseProvider selectedProvider, Profile? profile)
    {
        aliasRequestId++;
        provider = selectedProvider;
        RaiseProviderFields();

        isLoadingProfile = true;
        UseAlias = HasAliases && profile?.ConnectionAlias != null;
        ConnectionAlias = profile?.ConnectionAlias ?? "";
        AliasDirectory = (profile == null ? currentDefaultDirectory : profile.AliasDirectory) ?? "";
        AliasListStatus = "";
        ConnectionAliases = [];
        Raise(nameof(ConnectionAliases));
        isLoadingProfile = false;

        if (UseAlias)
        {
            _ = RefreshAliasesAsync();
        }
    }

    public void SetDefaultDirectory(string directory)
    {
        if (currentDefaultDirectory == directory)
        {
            return;
        }

        currentDefaultDirectory = directory;
        Raise(nameof(DefaultDirectory));
    }

    private void RaiseProviderFields()
    {
        Raise(nameof(HasAliases));
        Raise(nameof(DirectModeLabel));
        Raise(nameof(AliasModeLabel));
        Raise(nameof(ConnectionAliasLabel));
        Raise(nameof(AliasDirectoryLabel));
        Raise(nameof(AliasDirectoryToolTip));
        Raise(nameof(AliasBrowseTitle));
    }

    private void BrowseAliasFile()
    {
        if (provider.ConnectionFields.Aliases is not { } fields)
        {
            return;
        }

        string? path = interaction.ChooseFile(fields.BrowseTitle, $"{fields.FileName}|{fields.FileName}");
        if (path == null)
        {
            return;
        }
        if (!Path.GetFileName(path).Equals(fields.FileName, StringComparison.OrdinalIgnoreCase))
        {
            AliasListStatus = $"Choose a file named {fields.FileName}.";
            return;
        }

        currentDefaultDirectory = Path.GetDirectoryName(path);
        AliasDirectory = currentDefaultDirectory ?? "";
        _ = RefreshAliasesAsync(preserveCurrentAlias: false);
        IsAliasListOpen = true;
    }

    private async Task RefreshAliasesAsync(bool preserveCurrentAlias = true)
    {
        int requestId = ++aliasRequestId;
        if (!UseAlias || provider.ConnectionFields.Aliases is not { } fields)
        {
            return;
        }

        string directory = AliasDirectory.Trim();
        string[] aliases;
        string status;
        try
        {
            var selectedProvider = provider;
            aliases = await Task.Run(() => selectedProvider.ReadConnectionAliases(directory).ToArray());
            status = aliases.Length == 0 ? $"No aliases found in {fields.FileName}." : "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            aliases = [];
            status = $"Could not read connection aliases. {error.Message}";
        }

        if (requestId != aliasRequestId || !UseAlias || AliasDirectory.Trim() != directory)
        {
            return;
        }

        string previousAlias = preserveCurrentAlias ? ConnectionAlias : "";
        ConnectionAliases = aliases;
        Raise(nameof(ConnectionAliases));
        ConnectionAlias = aliases.FirstOrDefault(alias => alias.Equals(previousAlias, StringComparison.OrdinalIgnoreCase))
            ?? previousAlias;
        AliasListStatus = status;
    }
}
