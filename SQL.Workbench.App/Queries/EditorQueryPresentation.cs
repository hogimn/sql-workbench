using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;
using SqlWorkbench.Editor;

namespace SqlWorkbench.Queries;

internal static class EditorQueryPresentation
{
    public static string DescribeCompletedScript(int completed, int total, TimeSpan elapsed, string resultSummary,
        bool hasPendingChanges, bool clearedLocalTransaction) =>
        $"Completed {completed} of {total} statements · {elapsed.TotalSeconds:N2} s"
        + resultSummary + PendingChangesMessage(hasPendingChanges)
        + (clearedLocalTransaction ? Environment.NewLine + EditorTransactionCommands.RollbackFeedback(true) : "");

    public static string DescribeStoppedScript(int completed, int total, string resultSummary,
        bool hasPendingChanges, string reason) =>
        $"Stopped after {completed} of {total} statements"
        + resultSummary + PendingChangesMessage(hasPendingChanges) + $". {reason}";

    public static string DescribeError(Exception error, CancellationToken cancellationToken) =>
        cancellationToken.IsCancellationRequested ? $"Cancellation requested. {error.Message}" : error.Message;

    private static string PendingChangesMessage(bool hasPendingChanges) =>
        hasPendingChanges ? " · commit pending" : "";

    public static void ShowProgress(IQueryExecutionTab editor, SqlRunMode mode, int statementNumber, int statementCount)
    {
        editor.Results.Feedback = mode switch
        {
            SqlRunMode.StatementWithStatistics => "Collecting execution statistics…",
            SqlRunMode.Script => $"Running statement {statementNumber} of {statementCount}…",
            _ => "Executing…"
        };
    }

    public static void ShowResult(IQueryExecutionTab editor, bool isScript, int statementNumber, string sql, QueryResult result)
    {
        if (result.Rows == null)
        {
            return;
        }

        if (isScript)
        {
            editor.Results.AddScriptResult(statementNumber, result, sql);
        }
        else
        {
            editor.Results.ShowQueryResult(result, sql);
        }
    }

    public static string DescribeResult(SqlOperation operation, QueryResult result, TimeSpan elapsed, bool collectedStats)
    {
        string fetchStatus = (collectedStats, result.ReachedRowLimit) switch
        {
            (true, true) => " · grid limit reached. Run without statistics to export the full result.",
            (true, false) => " · all rows fetched",
            (_, true) => " · row limit reached",
            _ => ""
        };

        if (result.Rows is { } rows)
        {
            return $"{rows.Rows.Count:N0} rows fetched{fetchStatus} · {elapsed.TotalSeconds:N2} s";
        }

        return operation switch
        {
            SqlOperation.Commit => "Committed.",
            SqlOperation.Rollback => "Rolled back.",
            SqlOperation.AccessControl => "Privileges updated.",
            SqlOperation.SchemaDefinition => "DDL completed.",
            _ => result.AffectedRows is int affected
                ? $"{affected:N0} rows affected · {elapsed.TotalSeconds:N2} s"
                : $"Completed · {elapsed.TotalSeconds:N2} s"
        };
    }
}
