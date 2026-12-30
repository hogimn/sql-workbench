namespace SqlWorkbench.Queries;

internal static class EditorTransactionCommands
{
    public static string RollbackFeedback(bool clearedLocally) => clearedLocally
        ? "Connection lost. Local transaction state cleared. Server rollback could not be confirmed."
        : "Rolled back.";

    public static async Task<bool> FinishAsync(IQueryExecutionTab editor, bool commit)
    {
        if (editor.Database.Execution.IsBusy)
        {
            return false;
        }
        if (editor.Database.Execution.Session?.HasChanges != true)
        {
            return true;
        }

        try
        {
            await editor.Database.Execution.FinishAsync(commit);
            editor.Results.Feedback = commit ? "Committed." : RollbackFeedback(editor.Database.Execution.Session?.LastRollbackWasLocal == true);
            return true;
        }
        catch (Exception error)
        {
            editor.Results.Feedback = $"Transaction outcome could not be confirmed. {error.Message}";
            return false;
        }
    }
}
