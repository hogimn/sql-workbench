using SqlWorkbench.DatabaseProviders;

namespace SqlWorkbench.Connections;

internal sealed class DatabaseConnectionAttempt(IConnectionTester tester)
{
    public async Task<string> BuildAndTestAsync(IDatabaseProvider provider, Profile profile, string password)
    {
        var settings = DatabaseConnectionSettingsMapper.FromProfile(profile);
        string connectionString = provider.BuildConnectionString(settings, password);
        await tester.TestAsync(provider, connectionString);
        return connectionString;
    }
}
