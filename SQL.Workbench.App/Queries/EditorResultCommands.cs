using System.Data;
using System.Runtime.CompilerServices;

namespace SqlWorkbench.Queries;

internal sealed class EditorResultCommands(QueryHistoryRecorder historyRecorder)
{
    private readonly QueryHistoryRecorder history = historyRecorder;

    public Task FetchNextAsync(IQueryExecutionTab editor) => FetchAsync(editor, fetchAll: false);

    public Task FetchAllAsync(IQueryExecutionTab editor) => FetchAsync(editor, fetchAll: true);

    private async Task FetchAsync(IQueryExecutionTab editor, bool fetchAll)
    {
        if (editor.Database.ReadyConnection is not { } connection ||
            editor.Database.Execution.Session == null || editor.Results.ActiveResult is not { Cursor: { IsOpen: true } cursor } result)
        {
            return;
        }

        int offset = result.Table.Rows.Count;
        if (!result.HasRoomForPage)
        {
            return;
        }
        string progress = fetchAll
            ? $"Fetching up to the grid limit · {offset:N0} fetched…"
            : $"Fetching rows {offset + 1:N0}–{offset + QueryResult.PageSize:N0}…";
        await EditorOperationRunner.RunAsync(editor, progress, async cancellationToken =>
        {
            if (fetchAll)
            {
                await FetchAllRowsAsync(editor, connection.Profile, cursor, result, cancellationToken);
                editor.Results.Feedback = result.Cursor?.IsOpen == true
                    ? GridLimitFeedback(result)
                    : $"All rows fetched · {result.Table.Rows.Count:N0} total";
                return;
            }

            var next = await history.RecordAsync(connection.Profile, result.Sql,
                () => cursor.ReadPageAsync(fetchAll: false, cancellationToken), cancellationToken);
            int rows = next.Rows!.Rows.Count;
            editor.Results.AppendFetchedRows(result, next);
            editor.Results.Feedback = result.CanFetchNext && !result.HasRoomForPage ? GridLimitFeedback(result) :
                rows == 0 ? "No more rows." :
                $"Fetched {rows:N0} more · {result.Table.Rows.Count:N0} total" +
                (next.ReachedRowLimit ? "" : " · end of results");
        }, (error, cancellationToken) =>
        {
            if (fetchAll)
            {
                if (cursor.IsOpen)
                {
                    cursor.Cancel();
                }
                editor.Results.Feedback = cancellationToken.IsCancellationRequested
                    ? $"Fetch canceled · {result.Table.Rows.Count:N0} fetched. Run the query to restart fetching."
                    : error.Message;
                return;
            }
            editor.Results.Feedback = cancellationToken.IsCancellationRequested ? "Fetch canceled." : error.Message;
        });
        if (fetchAll)
        {
            editor.Results.RefreshDisplayedRows(result);
        }
    }

    private async Task FetchAllRowsAsync(IQueryExecutionTab editor, Profile profile, IQueryCursor cursor,
        QueryResultsViewModel.DisplayedResult result, CancellationToken cancellationToken)
    {
        await history.RecordAsync(profile, result.Sql, async () =>
        {
            while (cursor.IsOpen && result.HasRoomForPage)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var batch = await cursor.ReadPageAsync(fetchAll: true, cancellationToken);
                editor.Results.AppendFetchedRows(result, batch, refresh: false);
                editor.Results.Feedback = $"Fetching up to the grid limit · {result.Table.Rows.Count:N0} fetched…";
            }
            return result.Table.Rows.Count;
        }, cancellationToken);
    }

    private static string GridLimitFeedback(QueryResultsViewModel.DisplayedResult result) =>
        $"Grid limit reached · {result.Table.Rows.Count:N0} rows. Use Export full result to include remaining rows.";

    public static async IAsyncEnumerable<object?[]> ReadFullResultAsync(QueryResultsViewModel.DisplayedResult result,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        foreach (DataRow row in result.Table.Rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return row.ItemArray;
        }

        if (result.Cursor is not { IsOpen: true } cursor)
        {
            yield break;
        }
        try
        {
            while (cursor.IsOpen)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var page = await cursor.ReadPageAsync(fetchAll: true, cancellationToken).ConfigureAwait(false);
                using var rows = page.Rows ?? throw new InvalidOperationException("The database returned no rows.");
                foreach (DataRow row in rows.Rows)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    yield return row.ItemArray;
                }
            }
        }
        finally
        {
            if (cursor.IsOpen)
            {
                cursor.Cancel();
            }
        }
    }
}
