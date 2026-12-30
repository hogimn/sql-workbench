using SqlWorkbench.DatabaseProviders;
using Xunit;

namespace SqlWorkbench.DatabaseProvidersTests;

public sealed class DatabaseProviderCatalogTests
{
    [Fact]
    public void CatalogListsBothProvidersAndOneDefault()
    {
        Assert.Equal(1, DatabaseProviderCatalog.All.Select(provider => provider.Id).Count(name => DatabaseProviderCatalog.GetDatabase(name).IsDefault));
        Assert.Equal("Oracle", DatabaseProviderCatalog.Default.Name);
        Assert.Contains("Oracle", DatabaseProviderCatalog.All.Select(provider => provider.Id));
        Assert.Contains("SQL Server", DatabaseProviderCatalog.All.Select(provider => provider.Id));
    }

    [Fact]
    public void MissingProviderNameUsesDefault()
    {
        Assert.Same(DatabaseProviderCatalog.Default, DatabaseProviderCatalog.GetDatabase(""));
        Assert.Same(DatabaseProviderCatalog.Default, DatabaseProviderCatalog.GetEditorDatabase(null));
    }
}
