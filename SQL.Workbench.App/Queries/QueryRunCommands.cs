using System.Diagnostics;
using SqlWorkbench.DatabaseProviders.Contracts;

namespace SqlWorkbench.Queries;

internal sealed class QueryRunCommands(IQueryExecutionUi queryUi, QueryHistoryRecorder historyRecorder)
{
    private static readonly IReadOnlyDictionary<string, QueryParameter> NoBindValues =
        new Dictionary<string, QueryParameter>(StringComparer.OrdinalIgnoreCase);
    private readonly SqlExecutionService sqlExecution = new(historyRecorder);

    public async Task RunAsync(IQueryExecutionTab editor, SqlRunMode mode)
    {
        if (editor.Database.ReadyConnection is not { } connection)
        {
            return;
        }

        SqlRunRequest request;
        try
        {
            request = SqlRunRequest.Prepare(editor.SqlText, editor.CaretOffset, editor.SelectedText, mode, connection.Dialect);
        }
        catch (InvalidOperationException error)
        {
            editor.Results.Feedback = error.Message;
            return;
        }

        IReadOnlyDictionary<string, QueryParameter>? bindValues = request.BindNames.Count == 0
            ? NoBindValues
            : queryUi.PromptForBindValues(request.BindNames, connection.Profile.Target);
        if (bindValues == null || !ReferenceEquals(editor.Database.ReadyConnection, connection))
        {
            return;
        }

        var commands = request.CreateCommands(bindValues);
        await ExecuteAsync(editor, connection, request, commands);
    }

    private async Task ExecuteAsync(IQueryExecutionTab editor, TabConnection connection, SqlRunRequest request,
        IReadOnlyList<SqlCommandRequest> commands)
    {
        bool clearedLocalTransaction = false;
        int statementsCompleted = 0;
        QueryResult? lastResult = null;
        var timer = Stopwatch.StartNew();
        if (request.IsScript || !commands[0].Statement.EndsTransaction)
        {
            editor.Results.Clear();
        }

        await EditorOperationRunner.RunAsync(editor, "Executing…", async cancellationToken =>
        {
            var execution = editor.Database.Execution;
            var session = execution.GetSession(connection.CreateSession);
            await foreach (var result in sqlExecution.RunStatementsAsync(session, commands,
                connection.Profile, request.CollectStatistics,
                number => EditorQueryPresentation.ShowProgress(editor, request.Mode, number, commands.Count), cancellationToken))
            {
                var statement = commands[statementsCompleted].Statement;
                clearedLocalTransaction |= statement.Operation == SqlOperation.Rollback && session.LastRollbackWasLocal;
                lastResult = result;
                statementsCompleted++;
                editor.Database.SetLastExecutedObjectReferences(
                    request.ObjectReferencesForCompletedStatements(statementsCompleted));
                execution.NotifySessionChanged();
                EditorQueryPresentation.ShowResult(editor, request.IsScript, statementsCompleted, statement.Text, result);
            }
            if (request.IsScript)
            {
                editor.Results.Feedback = EditorQueryPresentation.DescribeCompletedScript(
                    statementsCompleted, commands.Count, timer.Elapsed, editor.Results.ScriptResultSummary,
                    session.HasChanges, clearedLocalTransaction);
                return;
            }
            if (lastResult != null)
            {
                editor.Results.Feedback = clearedLocalTransaction
                    ? EditorTransactionCommands.RollbackFeedback(true)
                    : EditorQueryPresentation.DescribeResult(commands[0].Statement.Operation, lastResult,
                        timer.Elapsed, request.CollectStatistics);
                if (lastResult.Plan is { } plan)
                {
                    queryUi.ShowExecutionPlan(editor.Name, connection.Profile.Target, plan);
                }
                else if (request.CollectStatistics)
                {
                    editor.Results.Feedback += Environment.NewLine + (lastResult.PlanFeedback ?? "The database returned no actual execution plan.");
                }
            }
        }, (error, cancellationToken) =>
        {
            string message = EditorQueryPresentation.DescribeError(error, cancellationToken);
            editor.Results.Feedback = request.IsScript
                ? EditorQueryPresentation.DescribeStoppedScript(statementsCompleted, commands.Count,
                    editor.Results.ScriptResultSummary, editor.Database.Execution.HasPendingChanges, message)
                : message;
        });
    }

}
