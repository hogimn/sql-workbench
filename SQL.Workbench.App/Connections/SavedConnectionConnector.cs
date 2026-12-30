using SqlWorkbench.DatabaseProviders;

namespace SqlWorkbench.Connections;

internal sealed class SavedConnectionConnector(
    DatabaseConnectionAttempt connectionAttempt,
    Func<string, string>? readPassword = null)
{
    private readonly Func<string, string> readPassword = readPassword ?? WindowsSavedPassword.Read;

    public Task<string> ConnectAsync(Profile profile)
    {
        if (profile.ProtectedPassword is not { } protectedPassword)
        {
            throw new InvalidOperationException("The saved connection does not include a password.");
        }

        var provider = DatabaseProviderCatalog.GetDatabase(profile.Provider);
        string password = readPassword(protectedPassword);
        return connectionAttempt.BuildAndTestAsync(provider, profile, password);
    }
}
