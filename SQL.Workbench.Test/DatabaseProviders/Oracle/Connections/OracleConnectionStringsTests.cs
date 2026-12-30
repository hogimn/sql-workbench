using Oracle.ManagedDataAccess.Client;
using SqlWorkbench.DatabaseProviders.Oracle.QueryExecution.Connections;
using Xunit;

namespace SqlWorkbench.DatabaseProvidersTests.Oracle.Connections;

public sealed class OracleConnectionStringsTests
{
    [Fact]
    public void DirectConnectionIncludesHostServiceAndCredentials()
    {
        string value = OracleConnectionStrings.BuildDirect("127.0.0.1", "1521", "FreePdb1", "workbench", "secret");
        var connection = new OracleConnectionStringBuilder(value);

        Assert.Equal("//127.0.0.1:1521/FreePdb1", connection.DataSource);
        Assert.Equal("workbench", connection.UserID);
        Assert.Equal("secret", connection.Password);
        Assert.False(connection.PersistSecurityInfo);
    }

    [Theory]
    [InlineData("bad host", "1521", "service", "workbench")]
    [InlineData("localhost", "0", "service", "workbench")]
    [InlineData("localhost", "1521", "bad/service", "workbench")]
    [InlineData("localhost", "1521", "service", "")]
    public void DirectConnectionRejectsInvalidSettings(string host, string port, string service, string username)
    {
        Assert.Throws<InvalidOperationException>(() =>
            OracleConnectionStrings.BuildDirect(host, port, service, username, "secret"));
    }

    [Fact]
    public void TnsConnectionUsesAliasAndRejectsInvalidAlias()
    {
        string value = OracleConnectionStrings.BuildTns("WORKBENCH", null, "workbench", "secret");
        var connection = new OracleConnectionStringBuilder(value);

        Assert.Equal("WORKBENCH", connection.DataSource);
        Assert.Throws<InvalidOperationException>(() =>
            OracleConnectionStrings.BuildTns("bad alias", null, "workbench", "secret"));
    }
}
