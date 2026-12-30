using Oracle.ManagedDataAccess.Client;
using SqlWorkbench.DatabaseProviders.QueryExecution.Connections;

namespace SqlWorkbench.DatabaseProviders.Oracle.QueryExecution.Connections;

public static class OracleConnectionStrings
{
    public static Task TestConnectionAsync(string connectionString) =>
        DatabaseConnectionTester.TestAsync(new OracleConnection(connectionString));

    public static string BuildDirect(string host, string port, string service, string username, string password)
    {
        var builder = CreateBuilder(username, password);
        if (!Uri.CheckHostName(host).Equals(UriHostNameType.Dns) && !System.Net.IPAddress.TryParse(host, out _))
        {
            throw new InvalidOperationException("Enter an Oracle host name or IP address.");
        }
        bool validPort = ConnectionStringValidation.TryReadPort(port, out int portNumber);
        bool validService = !string.IsNullOrWhiteSpace(service) &&
            service.All(character => char.IsLetterOrDigit(character) || character is '.' or '_' or '-' or '$');
        if (!validPort || !validService)
        {
            throw new InvalidOperationException("Enter a valid port and service name.");
        }

        string address = host.Contains(':') ? $"[{host}]" : host;
        builder.DataSource = $"//{address}:{portNumber}/{service}";
        return builder.ConnectionString;
    }

    public static string BuildTns(string alias, string? directory, string username, string password)
    {
        var builder = CreateBuilder(username, password);
        if (!TnsNames.IsAlias(alias))
        {
            throw new InvalidOperationException("Enter the TNS alias defined in tnsnames.ora.");
        }
        builder.DataSource = alias;
        if (!string.IsNullOrEmpty(directory))
        {
            if (!Path.IsPathFullyQualified(directory) || !File.Exists(Path.Combine(directory, TnsNames.FileName)))
            {
                throw new InvalidOperationException("Choose the folder containing tnsnames.ora.");
            }
            builder.TnsAdmin = directory;
        }
        return builder.ConnectionString;
    }

    private static OracleConnectionStringBuilder CreateBuilder(string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            throw new InvalidOperationException("Enter an Oracle user name.");
        }
        return new OracleConnectionStringBuilder
        {
            UserID = username,
            Password = password,
            PersistSecurityInfo = false
        };
    }
}
