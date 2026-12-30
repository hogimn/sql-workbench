using System.Data;
using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.DatabaseProviders.QueryExecution.Plans;

namespace SqlWorkbench.DatabaseProviders.QueryExecution.Queries;

public interface IQuerySession : IDisposable
{
    bool HasChanges => false;
    bool LastRollbackWasLocal => false;
    int PendingStatements => 0;
    long PendingAffectedRows => 0;
    Task<QueryResult> ExecuteAsync(SqlStatement statement, IReadOnlyList<QueryParameter> binds, CancellationToken cancellationToken);
    Task<QueryResult> ExecuteWithPlanAsync(SqlStatement statement, IReadOnlyList<QueryParameter> binds, CancellationToken cancellationToken) =>
        Task.FromException<QueryResult>(new NotSupportedException("Actual execution plans are not supported by this database."));
    Task<QueryResult> ExecuteWithPlanAsync(SqlStatement statement, IReadOnlyList<QueryParameter> binds,
        int maxRows, CancellationToken cancellationToken) => ExecuteWithPlanAsync(statement, binds, cancellationToken);
    Task FinishAsync(bool commit) => Task.CompletedTask;
}

public interface IQueryCursor : IDisposable
{
    bool IsOpen { get; }
    Task<QueryResult> ReadPageAsync(bool fetchAll, CancellationToken cancellationToken);
    void Cancel() => Dispose();
}

public sealed record QueryResult(DataTable? Rows, bool ReachedRowLimit, int? AffectedRows, IQueryCursor? Cursor = null,
    ExecutionPlan? Plan = null, string? PlanFeedback = null)
{
    public const int PageSize = 200;
}

public record QueryParameter(string Name, BindValueKind Kind, object Value);
