using System.Diagnostics;
using System.Text.Json;

namespace SqlWorkbench.Workspace;

public sealed class QueryHistoryRecorder(QueryHistoryStore history, Action<string> reportHistoryFailure)
{
    public async Task<T> RecordAsync<T>(Profile profile, string sql, Func<Task<T>> execute, CancellationToken cancellationToken)
    {
        var started = DateTime.Now;
        var timer = Stopwatch.StartNew();
        string outcome = "Failed";
        try
        {
            T result = await execute();
            outcome = "Succeeded";
            return result;
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            outcome = "Canceled";
            throw;
        }
        finally
        {
            var entry = new QueryHistoryEntry(started, profile with { ProtectedPassword = null }, sql, outcome, timer.Elapsed);
            try
            {
                await Task.Run(() => history.Append(entry), CancellationToken.None);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
            {
                reportHistoryFailure($"Could not save query history. {error.Message}");
            }
        }
    }
}
