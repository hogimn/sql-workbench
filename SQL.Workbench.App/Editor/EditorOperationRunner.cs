namespace SqlWorkbench.Editor;

internal static class EditorOperationRunner
{
    public static Task RunAsync(IQueryExecutionTab editor, string progress, Func<CancellationToken, Task> operation,
        Action<Exception, CancellationToken> handleError) =>
        editor.Database.Execution.RunAsync(async cancellationToken =>
        {
            editor.Results.Feedback = progress;
            try
            {
                await operation(cancellationToken);
            }
            catch (Exception error)
            {
                handleError(error, cancellationToken);
            }
        });
}
