namespace SqlWorkbench.Editor;

internal sealed class EditorTabActionFactory(
    QueryRunCommands queryRunCommands,
    ExecutionPlanCommands executionPlanCommands,
    EditorResultCommands resultCommands,
    Func<IQueryExecutionTab, bool, Task> exportResults)
{
    public IEditorTabActions Create(EditorTab editor) =>
        new EditorTabActions(editor, queryRunCommands, executionPlanCommands, resultCommands, exportResults);
}
