using SqlWorkbench.Editor;
using SqlWorkbench.Queries;

namespace SqlWorkbench.Plans;

internal sealed class ExecutionPlanCommands(IQueryExecutionUi queryUi)
{
    public async Task ExplainAsync(IQueryExecutionTab editor)
    {
        if (editor.Database.ReadyConnection is not { } connection)
        {
            return;
        }

        string target = connection.Profile.Target;
        try
        {
            var dialect = connection.Dialect;
            var statement = dialect.SelectStatement(editor.SqlText, editor.CaretOffset, editor.SelectedText);
            if (!dialect.CanExplain(statement))
            {
                editor.Results.Feedback = "Select a read query to explain.";
                return;
            }

            var binds = dialect.FindBindNames(statement.Text);
            if (binds.Count > 0)
            {
                editor.Results.Feedback = "Plans for statements with bind values are unavailable.";
                return;
            }

            await EditorOperationRunner.RunAsync(editor, "Loading estimated execution plan…", async cancellationToken =>
            {
                var plan = await connection.Database.ReadEstimatedPlanAsync(
                    connection.ConnectionString, statement.Text, cancellationToken);
                if (plan.Roots.Count == 0 && string.IsNullOrWhiteSpace(plan.Text))
                {
                    editor.Results.Feedback = "The database returned no execution plan.";
                    return;
                }

                editor.Results.Feedback = "Estimated plan ready.";
                queryUi.ShowExecutionPlan(editor.Name, target, plan);
            }, (error, cancellationToken) => editor.Results.Feedback = cancellationToken.IsCancellationRequested
                ? "Execution plan canceled."
                : error.Message);
        }
        catch (Exception error)
        {
            editor.Results.Feedback = error.Message;
        }
    }
}
