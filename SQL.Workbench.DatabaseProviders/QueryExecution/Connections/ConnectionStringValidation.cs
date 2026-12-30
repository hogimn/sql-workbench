namespace SqlWorkbench.DatabaseProviders.QueryExecution.Connections;

internal static class ConnectionStringValidation
{
    public static bool TryReadPort(string value, out int port) =>
        int.TryParse(value, out port) && port is >= 1 and <= 65535;
}
