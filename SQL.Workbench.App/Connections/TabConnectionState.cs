using System.Diagnostics;

namespace SqlWorkbench.Connections;

internal sealed class TabConnectionState(Profile? profile, TabConnection? connection)
{
    public TabConnection? Current { get; private set; } = connection;
    public Profile? Profile { get; private set; } = profile == null ? null : profile with { ProtectedPassword = null };
    public IDatabaseProvider Provider => Current?.Database ?? DatabaseProviderCatalog.GetEditorDatabase(Profile?.Provider);
    public ISqlDialect Dialect => SqlDialectCatalog.Get(Provider.Id);
    public EditorExecutionState Execution { get; } = new();
    public bool IsConnecting { get; set; }
    public int MetadataRequests { get; set; }
    public IReadOnlyList<string>? Schemas { get; set; }
    public string? SelectedSchema { get; set; }

    public TabConnection? ReadyConnection => !IsConnecting && !Execution.IsBusy ? Current : null;

    public bool CanChangeConnection => !IsConnecting && !Execution.IsBusy && !Execution.HasPendingChanges;

    public bool IsIdle(long timestamp, int idleMinutes) =>
        Current != null && CanChangeConnection && MetadataRequests == 0 && idleMinutes > 0 &&
        Stopwatch.GetElapsedTime(Execution.LastDatabaseActivity, timestamp) >= TimeSpan.FromMinutes(idleMinutes);

    public bool CanKeepResults(Profile nextProfile) =>
        Current == null && Profile is { } previous &&
        nextProfile.HasSameNameAndCredentialsTarget(previous);

    public void Connect(TabConnection next)
    {
        Execution.Dispose();
        Current = next;
        Profile = next.Profile with { ProtectedPassword = null };
        Execution.LastDatabaseActivity = Stopwatch.GetTimestamp();
        Schemas = null;
        SelectedSchema = null;
    }

    public void Disconnect()
    {
        Execution.Dispose();
        Current = null;
    }
}
