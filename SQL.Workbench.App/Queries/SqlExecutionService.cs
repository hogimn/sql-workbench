using System.Runtime.CompilerServices;
using SqlWorkbench.DatabaseProviders.Contracts;

namespace SqlWorkbench.Queries;

internal sealed record SqlCommandRequest(SqlStatement Statement, IReadOnlyList<QueryParameter> Binds);

internal sealed class SqlExecutionService(QueryHistoryRecorder history)
{
    public async IAsyncEnumerable<QueryResult> RunStatementsAsync(IQuerySession session,
        IReadOnlyList<SqlCommandRequest> commands, Profile profile, bool collectStatistics, Action<int> onStatementStarting,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        for (int index = 0; index < commands.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            onStatementStarting(index + 1);
            yield return await RunAsync(session, commands[index], profile, collectStatistics, cancellationToken);
        }
    }

    private Task<QueryResult> RunAsync(IQuerySession session, SqlCommandRequest command, Profile profile,
        bool collectStatistics, CancellationToken cancellationToken) =>
        history.RecordAsync(profile, command.Statement.Text, () => collectStatistics
            ? session.ExecuteWithPlanAsync(command.Statement, command.Binds, QueryResultsViewModel.MaxFetchedRows, cancellationToken)
            : session.ExecuteAsync(command.Statement, command.Binds, cancellationToken), cancellationToken);
}
