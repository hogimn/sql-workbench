namespace SqlWorkbench.Connections;

internal sealed record ConnectionDialogResult(
    IReadOnlyList<Profile> Profiles,
    string? DefaultAliasDirectory,
    Profile? ConnectedProfile,
    string? ConnectionString);

internal interface IConnectionDialogService
{
    ConnectionDialogResult Show(
        IReadOnlyList<Profile> profiles,
        Profile? preferredProfile,
        string? defaultAliasDirectory);
}
