using SqlWorkbench.DatabaseProviders;
using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;
using Xunit;

namespace SqlWorkbench.DatabaseProvidersTests;

public sealed class DatabaseProviderContractTests
{
    [Theory]
    [InlineData("Oracle")]
    [InlineData("SQL Server")]
    public void ProviderImplementsSharedContractsAndCreatesSession(string providerName)
    {
        IDatabaseProvider provider = DatabaseProviderCatalog.GetDatabase(providerName);

        Assert.IsType<IDatabaseMetadata>(provider.Metadata, exactMatch: false);

        var settings = new DatabaseConnectionSettings("127.0.0.1", provider.ConnectionFields.DefaultPort,
            "WorkbenchTest", "workbench");
        string connectionString = provider.BuildConnectionString(settings, "test-password");
        using IQuerySession session = provider.CreateSession(connectionString);

        Assert.False(session.HasChanges);
        Assert.Equal(provider.Name == "Oracle" ? settings.Username : "dbo", provider.DefaultSchema(settings));
    }
}
