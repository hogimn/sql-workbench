using System.Diagnostics;

namespace SqlWorkbench.Explorer;

internal static class DatabaseMetadataRequest
{
    public static async Task<T> RunAsync<T>(TabConnectionState connectionState, Func<Task<T>> read)
    {
        connectionState.MetadataRequests++;
        try
        {
            return await read();
        }
        finally
        {
            connectionState.MetadataRequests--;
            connectionState.Execution.LastDatabaseActivity = Stopwatch.GetTimestamp();
        }
    }
}
