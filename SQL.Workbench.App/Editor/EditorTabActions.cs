namespace SqlWorkbench.Editor;

internal interface IEditorTabActions
{
    Task RunAsync(SqlRunMode mode);
    Task ExplainAsync();
    void Format();
    void Cancel();
    Task FinishTransactionAsync(bool commit);
    Task ExportAsync();
    Task ExportFullAsync();
    Task FetchNextAsync();
    Task FetchAllAsync();
}

internal sealed class EditorTabActions(
    EditorTab editor,
    QueryRunCommands queryRunCommands,
    ExecutionPlanCommands executionPlanCommands,
    EditorResultCommands resultCommands,
    Func<IQueryExecutionTab, bool, Task> exportResults) : IEditorTabActions
{
    public Task RunAsync(SqlRunMode mode) => queryRunCommands.RunAsync(editor, mode);
    public Task ExplainAsync() => executionPlanCommands.ExplainAsync(editor);
    public void Format() => editor.FormatSql();
    public void Cancel() => editor.CancelOperation();
    public async Task FinishTransactionAsync(bool commit) =>
        _ = await EditorTransactionCommands.FinishAsync(editor, commit);
    public Task ExportAsync() => exportResults(editor, false);
    public Task ExportFullAsync() => exportResults(editor, true);
    public Task FetchNextAsync() => resultCommands.FetchNextAsync(editor);
    public Task FetchAllAsync() => resultCommands.FetchAllAsync(editor);
}
