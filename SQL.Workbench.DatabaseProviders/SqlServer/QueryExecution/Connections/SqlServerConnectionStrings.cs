using Microsoft.Data.SqlClient;
using SqlWorkbench.DatabaseProviders.QueryExecution.Connections;

namespace SqlWorkbench.DatabaseProviders.SqlServer.QueryExecution.Connections;

public static class SqlServerConnectionStrings
{
    public static string Build(string host, string port, string database, string username, string password, bool trustServerCertificate)
    {
        if (Uri.CheckHostName(host) == UriHostNameType.Unknown)
        {
            throw new InvalidOperationException("Enter a SQL Server host name or IP address.");
        }
        if (!ConnectionStringValidation.TryReadPort(port, out int portNumber))
        {
            throw new InvalidOperationException("Enter a valid SQL Server TCP port.");
        }
        if (string.IsNullOrWhiteSpace(database) || string.IsNullOrWhiteSpace(username))
        {
            throw new InvalidOperationException("Enter a database name and SQL Server user name.");
        }

        return new SqlConnectionStringBuilder
        {
            DataSource = $"tcp:{host},{portNumber}",
            InitialCatalog = database,
            UserID = username,
            Password = password,
            Encrypt = SqlConnectionEncryptOption.Mandatory,
            TrustServerCertificate = trustServerCertificate,
            MultipleActiveResultSets = true,
            PersistSecurityInfo = false
        }.ConnectionString;
    }

    public static Task TestConnectionAsync(string connectionString) =>
        DatabaseConnectionTester.TestAsync(new SqlConnection(connectionString));
}
