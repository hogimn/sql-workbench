using SqlWorkbench.DatabaseProviders;

namespace SqlWorkbench.Connections;

internal interface IConnectionTester
{
    Task TestAsync(IDatabaseProvider provider, string connectionString);
}

internal sealed class ProviderConnectionTester : IConnectionTester
{
    public Task TestAsync(IDatabaseProvider provider, string connectionString) =>
        provider.TestConnectionAsync(connectionString);
}
