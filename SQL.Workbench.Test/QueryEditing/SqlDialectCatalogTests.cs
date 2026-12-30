using SqlWorkbench.QueryEditing;
using Xunit;

namespace SqlWorkbench.QueryEditingTests;

public sealed class SqlDialectCatalogTests
{
    [Theory]
    [InlineData("Oracle")]
    [InlineData("SQL Server")]
    public void FindsTheDialectForEachDatabaseProvider(string providerName)
    {
        Assert.Equal(providerName, SqlDialectCatalog.Get(providerName).ProviderId);
    }

}
