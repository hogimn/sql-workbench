using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using SqlWorkbench.DatabaseProviders;

namespace SqlWorkbench.Connections;

internal sealed class ConnectionDialogViewModel : ViewModelBase
{
    private readonly IWorkbenchInteraction interaction;
    private readonly DatabaseConnectionAttempt connectionAttempt;
    private Profile? selectedProfile;
    private IDatabaseProvider selectedProvider;
    private string profileName = "";
    private string host = "localhost";
    private string port;
    private string service = "";
    private string username = "";
    private string password = "";
    private string idleDisconnectMinutes = Profile.DefaultIdleDisconnectMinutes.ToString(CultureInfo.CurrentCulture);
    private string feedback = "";
    private string feedbackBrushKey = "WorkbenchText";
    private bool trustServerCertificate;
    private bool rememberPassword = true;
    private bool isBusy;
    private bool isLoadingProfile;
    private string? protectedPassword;

    public ConnectionAliasViewModel AliasSelection { get; }
    public ObservableCollection<IDatabaseProvider> Providers { get; } = new(DatabaseProviderCatalog.All);
    public ObservableCollection<ConnectionOptionValue> ConnectionOptions { get; } = [];
    public IReadOnlyList<Profile> SavedProfiles { get; private set; } = [];
    public string? DefaultAliasDirectory => AliasSelection.DefaultDirectory;
    public Profile? SelectedProfile
    {
        get => selectedProfile;
        set
        {
            if (Set(ref selectedProfile, value) && !isLoadingProfile)
            {
                LoadProfile(value);
            }
        }
    }
    public IDatabaseProvider SelectedProvider
    {
        get => selectedProvider;
        set
        {
            var previousProvider = selectedProvider;
            if (Set(ref selectedProvider, value))
            {
                bool changedProvider = previousProvider.Id != value.Id;
                UpdateProviderFields(changedProvider ? null : SelectedProfile);
                if (!isLoadingProfile)
                {
                    Port = value.ConnectionFields.DefaultPort;
                    Service = "";
                    Password = "";
                    TrustServerCertificate = false;
                }
            }
        }
    }
    public string ProfileName { get => profileName; set => Set(ref profileName, value); }
    public string Host { get => host; set => Set(ref host, value); }
    public string Port { get => port; set => Set(ref port, value); }
    public string Service { get => service; set => Set(ref service, value); }
    public string Username { get => username; set => Set(ref username, value); }
    public string Password { get => password; set { if (Set(ref password, value)) Raise(nameof(PasswordLabel)); } }
    public string IdleDisconnectMinutes { get => idleDisconnectMinutes; set => Set(ref idleDisconnectMinutes, value); }
    public string Feedback { get => feedback; private set => Set(ref feedback, value); }
    public string FeedbackBrushKey { get => feedbackBrushKey; private set => Set(ref feedbackBrushKey, value); }
    public bool TrustServerCertificate { get => trustServerCertificate; set => Set(ref trustServerCertificate, value); }
    public bool RememberPassword { get => rememberPassword; set => Set(ref rememberPassword, value); }
    public bool IsBusy { get => isBusy; private set { if (Set(ref isBusy, value)) { Raise(nameof(IsFieldsEnabled)); } } }
    public bool IsFieldsEnabled => !IsBusy;
    public bool ShowsTrustServerCertificate => SelectedProvider.ConnectionFields.TrustServerCertificateLabel != null;
    public string? TrustServerCertificateLabel => SelectedProvider.ConnectionFields.TrustServerCertificateLabel;
    public string? TrustServerCertificateToolTip => SelectedProvider.ConnectionFields.TrustServerCertificateToolTip;
    public string DatabaseLabel => SelectedProvider.ConnectionFields.DatabaseLabel;
    public string PasswordLabel => protectedPassword == null ? "_Password" : "_Password (saved)";
    public bool CanDeleteProfile => SelectedProfile != null;
    public RelayCommand NewProfileCommand { get; }
    public RelayCommand SaveProfileCommand { get; }
    public RelayCommand DeleteProfileCommand { get; }
    public AsyncRelayCommand TestConnectionCommand { get; }
    public AsyncRelayCommand ConnectCommand { get; }
    public event Action<bool>? CloseRequested;

    public ConnectionDialogViewModel(IReadOnlyList<Profile> profiles, Profile? preferred, string? aliasDirectory,
        IWorkbenchInteraction interaction, IConnectionTester? connectionTester = null)
    {
        this.interaction = interaction;
        connectionAttempt = new DatabaseConnectionAttempt(connectionTester ?? new ProviderConnectionTester());
        AliasSelection = new ConnectionAliasViewModel(interaction, aliasDirectory);
        selectedProvider = DatabaseProviderCatalog.Default;
        port = selectedProvider.ConnectionFields.DefaultPort;
        SavedProfiles = SortProfiles(profiles);
        NewProfileCommand = new RelayCommand(NewProfile);
        SaveProfileCommand = new RelayCommand(SaveProfile);
        DeleteProfileCommand = new RelayCommand(DeleteProfile);
        TestConnectionCommand = new AsyncRelayCommand(() => TestConnectionAsync(false), () => !IsBusy);
        ConnectCommand = new AsyncRelayCommand(() => TestConnectionAsync(true), () => !IsBusy);
        var selected = SavedProfiles.FirstOrDefault(item => item.Name.Equals(preferred?.Name, StringComparison.OrdinalIgnoreCase))
            ?? (SavedProfiles.Count > 0 ? SavedProfiles[0] : null);
        LoadProfile(selected);
    }

    public IReadOnlyList<Profile> GetProfiles() => SavedProfiles;

    private void LoadProfile(Profile? profile)
    {
        isLoadingProfile = true;
        selectedProfile = profile;
        Raise(nameof(SelectedProfile));
        protectedPassword = profile?.ProtectedPassword;
        selectedProvider = DatabaseProviderCatalog.GetDatabase(string.IsNullOrEmpty(profile?.Provider)
            ? DatabaseProviderCatalog.Default.Id : profile.Provider);
        Raise(nameof(SelectedProvider));
        UpdateProviderFields(profile);
        ProfileName = profile?.Name ?? "";
        Host = profile?.Host ?? "localhost";
        Port = profile?.Port ?? SelectedProvider.ConnectionFields.DefaultPort;
        Service = profile?.Service ?? "";
        Username = profile?.Username ?? "";
        Password = "";
        TrustServerCertificate = profile?.TrustServerCertificate == true;
        IdleDisconnectMinutes = (profile?.IdleDisconnectMinutes ?? Profile.DefaultIdleDisconnectMinutes).ToString(CultureInfo.CurrentCulture);
        RememberPassword = true;
        Raise(nameof(CanDeleteProfile));
        Raise(nameof(PasswordLabel));
        isLoadingProfile = false;
    }

    private void UpdateProviderFields(Profile? profile)
    {
        AliasSelection.Load(SelectedProvider, profile);
        RaiseProviderFields();
        ConnectionOptions.Clear();
        foreach (var option in SelectedProvider.ConnectionOptions)
        {
            ConnectionOptions.Add(new ConnectionOptionValue(option,
                profile?.ConnectionOptions?.GetValueOrDefault(option.Key) ?? option.DefaultValue));
        }
    }

    private void RaiseProviderFields()
    {
        Raise(nameof(ShowsTrustServerCertificate));
        Raise(nameof(TrustServerCertificateLabel));
        Raise(nameof(TrustServerCertificateToolTip));
        Raise(nameof(DatabaseLabel));
    }

    private void NewProfile()
    {
        LoadProfile(null);
        ShowFeedback("");
    }

    private void SaveProfile()
    {
        try
        {
            var candidate = ReadProfile();
            string currentPassword = Password;
            SelectedProvider.BuildConnectionString(DatabaseConnectionSettingsMapper.FromProfile(candidate), currentPassword);
            if (RememberPassword)
            {
                candidate = candidate with { ProtectedPassword = ConnectionProfileValidation.FindSavedPassword(candidate, selectedProfile) };
            }
            StoreProfile(candidate);
            Password = currentPassword;
            ShowFeedback("Profile saved.");
        }
        catch (Exception error)
        {
            ShowFeedback(error.Message, "WorkbenchDangerText");
        }
    }

    private void DeleteProfile()
    {
        if (SelectedProfile is not { } saved || !interaction.Confirm($"Remove saved profile {saved.Name}?",
                "Remove profile", MessageBoxButton.OKCancel, MessageBoxImage.Question))
        {
            return;
        }

        var remaining = SavedProfiles.Where(profile => profile != saved).ToArray();
        SavedProfiles = SortProfiles(remaining);
        Raise(nameof(SavedProfiles));
        LoadProfile(null);
        ShowFeedback("Profile removed.");
    }

    private async Task TestConnectionAsync(bool connectOnSuccess)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        ShowFeedback("Connecting…");
        try
        {
            var candidate = ReadProfile();
            string candidatePassword = Password;
            string? savedPassword = ConnectionProfileValidation.FindSavedPassword(candidate, selectedProfile);
            bool useSavedPassword = candidatePassword.Length == 0 && savedPassword != null;
            if (useSavedPassword)
            {
                candidatePassword = WindowsSavedPassword.Read(savedPassword!);
            }
            if (candidatePassword.Length == 0)
            {
                ShowFeedback("Enter the password for this connection.", "WorkbenchDangerText");
                return;
            }

            string connectionString = await connectionAttempt.BuildAndTestAsync(
                SelectedProvider, candidate, candidatePassword);
            ShowFeedback("Connection succeeded.", "WorkbenchSuccessText");
            if (!connectOnSuccess)
            {
                return;
            }

            if (RememberPassword)
            {
                candidate = candidate with
                {
                    ProtectedPassword = useSavedPassword ? savedPassword : WindowsSavedPassword.Protect(candidatePassword)
                };
            }
            StoreProfile(candidate);
            ConnectedProfile = candidate;
            ConnectionString = connectionString;
            CloseRequested?.Invoke(true);
        }
        catch (Exception error)
        {
            ShowFeedback(error.Message, "WorkbenchDangerText");
        }
        finally
        {
            IsBusy = false;
        }
    }

    public Profile? ConnectedProfile { get; private set; }
    public string? ConnectionString { get; private set; }

    private Profile ReadProfile()
    {
        if (!Providers.Contains(SelectedProvider))
        {
            throw new InvalidOperationException("Choose an available database type.");
        }
        var options = ConnectionOptions.ToDictionary(option => option.Key, option => option.Value, StringComparer.Ordinal);
        bool useAlias = AliasSelection.HasAliases && AliasSelection.UseAlias;
        var input = new ConnectionProfileInput(ProfileName, Host, Port, Service, Username, IdleDisconnectMinutes,
            useAlias ? AliasSelection.ConnectionAlias : null, AliasSelection.AliasDirectory, TrustServerCertificate);
        return input.ToProfile(SelectedProvider, options, SavedProfiles, selectedProfile);
    }

    private void StoreProfile(Profile profile)
    {
        if (profile.AliasDirectory is { } directory && directory != selectedProfile?.AliasDirectory)
        {
            AliasSelection.SetDefaultDirectory(directory);
        }

        SavedProfiles = SortProfiles(SavedProfiles.Where(entry => entry != selectedProfile).Append(profile));
        Raise(nameof(SavedProfiles));
        LoadProfile(profile);
    }

    private void ShowFeedback(string message, string brushKey = "WorkbenchText")
    {
        Feedback = message;
        FeedbackBrushKey = brushKey;
    }

    private static Profile[] SortProfiles(IEnumerable<Profile> profiles) =>
        [.. profiles.OrderBy(profile => profile.Name, StringComparer.OrdinalIgnoreCase)];
}

internal sealed class ConnectionOptionValue(ConnectionOption option, string value) : ViewModelBase
{
    private string currentValue = value;

    public string Key => option.Key;
    public string Label => option.Label;
    public string Value { get => currentValue; set => Set(ref currentValue, value); }
}
