using System.Data.Common;

namespace SqlWorkbench.DatabaseProviders.QueryExecution.Connections;

internal static class DatabaseConnectionTester
{
    public static async Task TestAsync(DbConnection connection)
    {
        using (connection)
        {
            await connection.OpenAsync();
        }
    }
}
