using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;
using SqlWorkbench.DatabaseProviders.QueryExecution.Plans;
using System.Data;
using System.IO;
using System.Windows.Controls;
using SqlWorkbench.Connections;
using SqlWorkbench.DatabaseProviders;
using SqlWorkbench.Editor;
using SqlWorkbench.Queries;
using SqlWorkbench.Workspace;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed partial class WorkbenchSmokeTests
{
    [Fact]
    public Task ThirdProviderAppearsInThePickerAndRunsAfterWorkspaceReload() => RunOnUiAsync(async () =>
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.ProviderFixture.");
        var profile = new Profile("Fixture", "localhost", "9999", "demo", "demo", Provider: "fixture");
        var queryUi = new RecordingQueryExecutionUi();

        try
        {
            var store = new WorkspaceStore(Path.Combine(directory.FullName, "workspace.json"));
            store.Save(new WorkspaceState(profile));
            var restored = Assert.IsType<Profile>(store.Load().Profile);
            var dialog = new ConnectionDialog([restored], restored, null);
            dialog.Show();
            var picker = Assert.IsType<ComboBox>(dialog.FindName("ProviderPicker"));
            Assert.Equal("fixture", Assert.IsType<IDatabaseProvider>(picker.SelectedItem, exactMatch: false).Id);

            var connection = new TabConnection(restored, "demo");
            var editor = new EditorTab("SELECT 42", "Fixture", 14, new TabConnectionState(restored, connection));
            var history = new QueryHistoryStore(Path.Combine(directory.FullName, "history.json"));
            try
            {
                await new QueryRunCommands(queryUi, new QueryHistoryRecorder(history, _ => { }))
                    .RunAsync(editor, SqlRunMode.Statement);
                Assert.Equal("SELECT 42", Assert.Single(editor.Results.ActiveResult!.Table.Rows.Cast<DataRow>())[0]);
                Assert.Equal(0, queryUi.BindPromptCount);
                Assert.Equal(0, queryUi.PlanCount);
            }
            finally
            {
                editor.Disconnect();
                dialog.Close();
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    });

    [Fact]
    public Task CancelingLargeFetchKeepsTheUiResponsiveAndReleasesTheCursor() => RunOnUiAsync(async () =>
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.FetchFixture.");
        var profile = new Profile("Fixture", "localhost", "9999", "demo", "demo", Provider: "fixture");
        var editor = new EditorTab("SELECT 42", "Fixture", 14, new TabConnectionState(profile, new TabConnection(profile, "demo")));
        var history = new QueryHistoryStore(Path.Combine(directory.FullName, "history.json"));
        var commands = new EditorResultCommands(new QueryHistoryRecorder(history, _ => { }));
        using var cursor = new PausedCursor();
        var rows = new DataTable();
        rows.Columns.Add("ID", typeof(int));
        for (int i = 0; i < QueryResult.PageSize; i++)
        {
            rows.Rows.Add(i);
        }

        try
        {
            editor.ExecutionState.GetSession(() => new TabConnection(profile, "demo").CreateSession());
            editor.Results.ShowQueryResult(new QueryResult(rows, true, null, cursor), "SELECT 42");

            var fetch = commands.FetchAllAsync(editor);
            await cursor.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await System.Windows.Threading.Dispatcher.Yield();
            Assert.True(editor.ExecutionState.IsBusy);
            editor.CancelOperation();
            await fetch.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.False(editor.ExecutionState.IsBusy);
            Assert.False(cursor.IsOpen);
            Assert.Equal(QueryResult.PageSize, editor.Results.ActiveResult!.Table.Rows.Count);
            Assert.StartsWith("Fetch canceled", editor.Results.Feedback, StringComparison.Ordinal);
        }
        finally
        {
            editor.Disconnect();
            directory.Delete(recursive: true);
        }
    });

    private sealed class PausedCursor : IQueryCursor
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool IsOpen { get; private set; } = true;

        public async Task<QueryResult> ReadPageAsync(bool fetchAll, CancellationToken cancellationToken)
        {
            Started.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("The test cursor must be canceled.");
        }

        public void Dispose() => IsOpen = false;
    }

    private sealed class RecordingQueryExecutionUi : IQueryExecutionUi
    {
        public int BindPromptCount { get; private set; }
        public int PlanCount { get; private set; }

        public IReadOnlyDictionary<string, QueryParameter>? PromptForBindValues(IReadOnlyList<string> names, string target)
        {
            BindPromptCount++;
            return new Dictionary<string, QueryParameter>(StringComparer.OrdinalIgnoreCase);
        }

        public void ShowExecutionPlan(string tabName, string target, ExecutionPlan plan) => PlanCount++;
    }
}
