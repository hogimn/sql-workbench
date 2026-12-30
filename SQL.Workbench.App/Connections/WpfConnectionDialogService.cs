using System.Windows;

namespace SqlWorkbench.Connections;

internal sealed class WpfConnectionDialogService(Window owner) : IConnectionDialogService
{
    public ConnectionDialogResult Show(
        IReadOnlyList<Profile> profiles,
        Profile? preferredProfile,
        string? defaultAliasDirectory)
    {
        var dialog = new ConnectionDialog(profiles, preferredProfile, defaultAliasDirectory) { Owner = owner };
        bool connected = dialog.ShowDialog() == true;
        return new ConnectionDialogResult(
            dialog.Profiles,
            dialog.DefaultAliasDirectory,
            connected ? dialog.Profile : null,
            connected ? dialog.ConnectionString : null);
    }
}
