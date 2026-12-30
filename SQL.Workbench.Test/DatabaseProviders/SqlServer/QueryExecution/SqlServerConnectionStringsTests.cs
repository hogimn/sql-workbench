using Microsoft.Data.SqlClient;
using SqlWorkbench.DatabaseProviders.SqlServer.QueryExecution.Connections;
using Xunit;

namespace SqlWorkbench.DatabaseProvidersTests.SqlServer.QueryExecution;

public sealed class SqlServerConnectionStringsTests
{
    [Fact]
    public void BuildsEncryptedTcpConnectionWithCredentials()
    {
        string value = SqlServerConnectionStrings.Build("localhost", "14339", "Workbench", "demo", "secret", true);
        var connection = new SqlConnectionStringBuilder(value);

        Assert.Equal("tcp:localhost,14339", connection.DataSource);
        Assert.Equal("Workbench", connection.InitialCatalog);
        Assert.Equal("demo", connection.UserID);
        Assert.Equal("secret", connection.Password);
        Assert.Equal(SqlConnectionEncryptOption.Mandatory, connection.Encrypt);
        Assert.True(connection.TrustServerCertificate);
    }

    [Theory]
    [InlineData("bad host", "1433", "database", "user")]
    [InlineData("localhost", "0", "database", "user")]
    [InlineData("localhost", "1433", "", "user")]
    [InlineData("localhost", "1433", "database", "")]
    public void RejectsInvalidSettings(string host, string port, string database, string username)
    {
        Assert.Throws<InvalidOperationException>(() =>
            SqlServerConnectionStrings.Build(host, port, database, username, "secret", false));
    }
}
