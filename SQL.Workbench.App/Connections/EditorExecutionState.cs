using System.Diagnostics;

namespace SqlWorkbench.Connections;

public sealed class EditorExecutionState : IDisposable
{
    // A tab owns this state and performs transitions on its UI context.
    internal event Action? Changed;

    public IQuerySession? Session { get; private set; }
    private CancellationTokenSource? activeOperation;

    public bool CanCancel => activeOperation is { IsCancellationRequested: false };
    public bool IsRunning => activeOperation != null;
    private bool finishingTransaction;
    public bool IsBusy => IsRunning || finishingTransaction;
    public bool HasPendingChanges => Session?.HasChanges == true;
    public long LastDatabaseActivity { get; set; } = Stopwatch.GetTimestamp();

    public IQuerySession GetSession(Func<IQuerySession> createSession) => Session ??= createSession();

    public void CancelOperation()
    {
        if (activeOperation is not { IsCancellationRequested: false } cancellation)
        {
            return;
        }

        try
        {
            cancellation.Cancel();
        }
        finally
        {
            Changed?.Invoke();
        }
    }

    internal void NotifySessionChanged() => Changed?.Invoke();

    public async Task RunAsync(Func<CancellationToken, Task> run)
    {
        if (IsBusy)
        {
            throw new InvalidOperationException("This editor already has an active database operation.");
        }

        using var cancellation = new CancellationTokenSource();
        activeOperation = cancellation;
        try
        {
            Changed?.Invoke();
            await run(cancellation.Token);
        }
        finally
        {
            activeOperation = null;
            LastDatabaseActivity = Stopwatch.GetTimestamp();
            Changed?.Invoke();
        }
    }

    public async Task FinishAsync(bool commit)
    {
        if (IsBusy)
        {
            throw new InvalidOperationException("Finish the current operation before ending the transaction.");
        }
        if (!HasPendingChanges)
        {
            return;
        }
        finishingTransaction = true;
        try
        {
            Changed?.Invoke();
            await Session!.FinishAsync(commit);
        }
        finally
        {
            finishingTransaction = false;
            LastDatabaseActivity = Stopwatch.GetTimestamp();
            Changed?.Invoke();
        }
    }

    public void Dispose()
    {
        Session?.Dispose();
        Session = null;
    }
}
