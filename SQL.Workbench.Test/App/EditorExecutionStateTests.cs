using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;
using SqlWorkbench.Connections;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed class EditorExecutionStateTests
{
    [Fact]
    public async Task ActiveOperationCannotFinishAndCanBeCanceled()
    {
        using var state = new EditorExecutionState();
        var operation = state.RunAsync(token => Task.Delay(Timeout.InfiniteTimeSpan, token));

        Assert.True(state.IsBusy);
        Assert.True(state.CanCancel);
        await Assert.ThrowsAsync<InvalidOperationException>(() => state.FinishAsync(commit: true));

        state.CancelOperation();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation);
        Assert.False(state.IsBusy);
        Assert.False(state.CanCancel);
    }

    [Fact]
    public async Task FailedCommitKeepsPendingChangesAndAllowsRollback()
    {
        using var state = new EditorExecutionState();
        var session = new PendingSession();
        state.GetSession(() => session);

        Task finish = state.FinishAsync(commit: true);
        Assert.True(state.IsBusy);
        await Assert.ThrowsAsync<InvalidOperationException>(() => state.RunAsync(_ => Task.CompletedTask));

        session.Commit.SetException(new InvalidOperationException("Connection lost."));
        await Assert.ThrowsAsync<InvalidOperationException>(() => finish);
        Assert.False(state.IsBusy);
        Assert.True(state.HasPendingChanges);

        await state.FinishAsync(commit: false);

        Assert.False(state.HasPendingChanges);
        Assert.False(state.IsBusy);
        Assert.Same(session, state.GetSession(() => throw new InvalidOperationException()));
    }

    [Fact]
    public async Task FailedOperationReleasesTheTabForTheNextOperation()
    {
        using var state = new EditorExecutionState();
        state.LastDatabaseActivity = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            state.RunAsync(_ => throw new InvalidOperationException("Query failed.")));

        Assert.False(state.IsBusy);
        Assert.True(state.LastDatabaseActivity > 0);
        await state.RunAsync(token =>
        {
            Assert.False(token.IsCancellationRequested);
            Assert.True(state.IsBusy);
            return Task.CompletedTask;
        });
        Assert.False(state.IsBusy);
    }

    private sealed class PendingSession : IQuerySession
    {
        public TaskCompletionSource Commit { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool HasChanges { get; private set; } = true;

        public Task<QueryResult> ExecuteAsync(
            SqlStatement statement,
            IReadOnlyList<QueryParameter> binds,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task FinishAsync(bool commit)
        {
            if (commit)
            {
                return Commit.Task;
            }
            HasChanges = false;
            return Task.CompletedTask;
        }

        public void Dispose() { }
    }
}
