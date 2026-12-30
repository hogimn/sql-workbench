using SqlWorkbench.DatabaseProviders;
using SqlWorkbench.Workspace;

namespace SqlWorkbench.Connections;

internal static class DatabaseConnectionSettingsMapper
{
    public static DatabaseConnectionSettings FromProfile(Profile profile) => new(profile.Host, profile.Port,
        profile.Service, profile.Username, profile.ConnectionAlias, profile.AliasDirectory,
        profile.TrustServerCertificate, profile.ConnectionOptions);
}
