namespace SqlWorkbench.Connections;

internal interface IConnectionCoordinatorView
{
    IConnectionTab? ActiveEditor { get; }
    IReadOnlyList<IConnectionTab> OpenEditors { get; }
    bool IsClosingTabs { get; }
    bool IsWindowLoaded { get; }
    IConnectionTab AddEditorTab();
    bool IsEditorOpen(IConnectionTab editor);
    string UniqueTabTitle(string title, IConnectionTab? excluded);
    void UpdateConnectionControls();
    Task RefreshExplorerAsync();
    void SaveWorkspace();
    void ReportStatus(string message);
}

internal interface IConnectionTab
{
    TabConnectionState Database { get; }
    string Name { get; }
    bool CanSetDefaultTitle { get; }
    void SetDefaultTitle(string title);
    void SetFeedback(string message);
    void Connect(TabConnection connection);
    void Disconnect();
    void UpdateControls();
}

internal sealed class ConnectionCoordinator(
    WorkspaceSession workspace,
    SavedConnectionConnector savedConnectionConnector,
    IConnectionDialogService connectionDialog,
    IConnectionCoordinatorView view)
{
    public Task OpenConnectionsAsync() =>
        OpenConnectionAsync(view.ActiveEditor?.Database.Profile ?? workspace.LastProfile);

    public Task AddConnectionAsync() => OpenConnectionAsync(null);

    public Task SelectConnectionAsync(Profile profile) => view.ActiveEditor is { } editor
        ? ConnectSavedProfileAsync(editor, profile)
        : OpenConnectionAsync(profile);

    public async Task ReconnectActiveTabAsync()
    {
        if (view.ActiveEditor is { Database.Current: null } editor && FindSavedProfile(editor.Database.Profile) is { } saved)
        {
            await ConnectSavedProfileAsync(editor, saved);
        }
    }

    public async Task DisconnectIdleTabsAsync(long currentTimestamp)
    {
        if (view.IsClosingTabs)
        {
            return;
        }

        bool activeTabDisconnected = false;
        foreach (IConnectionTab editor in view.OpenEditors)
        {
            if (editor.Database.Current is not { } connection)
            {
                continue;
            }

            Profile profile = FindSavedProfile(connection.Profile) ?? connection.Profile;
            int idleMinutes = profile.IdleDisconnectMinutes;
            if (!editor.Database.IsIdle(currentTimestamp, idleMinutes))
            {
                continue;
            }

            try
            {
                editor.Disconnect();
            }
            catch (Exception error)
            {
                editor.SetFeedback($"Could not release the idle database session. {error.Message}");
                editor.Database.Execution.LastDatabaseActivity = currentTimestamp;
                continue;
            }

            editor.SetFeedback($"Disconnected after {idleMinutes} minutes of inactivity.");
            editor.UpdateControls();
            activeTabDisconnected |= view.ActiveEditor == editor;
        }

        if (activeTabDisconnected)
        {
            view.UpdateConnectionControls();
            await view.RefreshExplorerAsync();
        }
    }

    public Profile? FindSavedProfile(Profile? profile)
    {
        if (profile == null)
        {
            return null;
        }

        return workspace.Profiles.FirstOrDefault(saved => saved.HasSameNameAndCredentialsTarget(profile));
    }

    public async Task ConnectSavedProfileAsync(IConnectionTab editor, Profile saved)
    {
        if (!CanChangeConnection(editor))
        {
            return;
        }
        if (saved.ProtectedPassword == null)
        {
            await OpenConnectionAsync(saved);
            return;
        }

        editor.Database.IsConnecting = true;
        editor.UpdateControls();
        editor.SetFeedback($"Connecting to {saved.Name}…");
        view.UpdateConnectionControls();
        try
        {
            string connectionString = await savedConnectionConnector.ConnectAsync(saved);
            bool tabStillOpen = view.IsWindowLoaded && !view.IsClosingTabs && view.IsEditorOpen(editor);
            bool profileStillMatches = FindSavedProfile(saved) == saved;
            if (tabStillOpen && profileStillMatches)
            {
                await SetTabConnectionAsync(editor, saved, connectionString);
            }
        }
        catch (Exception error)
        {
            editor.SetFeedback(error.Message);
        }
        finally
        {
            editor.Database.IsConnecting = false;
            if (view.IsEditorOpen(editor))
            {
                editor.UpdateControls();
            }
            view.UpdateConnectionControls();
        }
    }

    private bool CanChangeConnection(IConnectionTab? editor)
    {
        if (view.IsClosingTabs || editor?.Database.CanChangeConnection == false)
        {
            view.ReportStatus("Finish the query or resolve the pending transaction in this tab before changing its connection.");
            return false;
        }

        return true;
    }

    private async Task OpenConnectionAsync(Profile? preferredProfile)
    {
        IConnectionTab? editor = view.ActiveEditor;
        if (!CanChangeConnection(editor))
        {
            return;
        }

        ConnectionDialogResult result = connectionDialog.Show(
            workspace.Profiles,
            preferredProfile,
            workspace.DefaultAliasDirectory);
        bool connectionSettingsChanged = workspace.UpdateConnections(result.Profiles, result.DefaultAliasDirectory);
        if (result.ConnectedProfile == null || result.ConnectionString == null)
        {
            if (connectionSettingsChanged)
            {
                view.UpdateConnectionControls();
                view.SaveWorkspace();
            }
            return;
        }

        await SetTabConnectionAsync(editor ?? view.AddEditorTab(), result.ConnectedProfile, result.ConnectionString);
    }

    private async Task SetTabConnectionAsync(IConnectionTab editor, Profile profile, string connectionString)
    {
        workspace.RememberConnection(profile);
        editor.Connect(new TabConnection(profile, connectionString));
        if (editor.CanSetDefaultTitle)
        {
            editor.SetDefaultTitle(view.UniqueTabTitle(profile.Name, editor));
        }

        editor.UpdateControls();
        view.UpdateConnectionControls();
        view.SaveWorkspace();
        if (view.ActiveEditor == editor)
        {
            await view.RefreshExplorerAsync();
        }
    }
}
