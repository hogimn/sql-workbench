using System.Data;
using System.IO;
using System.Windows;
using SqlWorkbench.Connections;
using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;
using SqlWorkbench.Editor;
using SqlWorkbench.Plans;
using SqlWorkbench.Queries;
using SqlWorkbench.Results;
using SqlWorkbench.Workspace;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed partial class WorkbenchSmokeTests
{
    [WindowsSqlServerFact]
    public Task SqlServerShowsBothPlansAndKeepsQueryRowsInTheGrid() => RunOnUiAsync(async () =>
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.SqlServerPlans.");
        string connectionString = Environment.GetEnvironmentVariable("SQL_WORKBENCH_SQLSERVER_CONNECTION")!;
        var profile = new Profile("SQL Server", "localhost", "14339", "master", "sa", Provider: "SQL Server");
        var database = new TabConnectionState(profile, new TabConnection(profile, connectionString));
        var editor = new EditorTab("SELECT TOP (1) 42 AS answer FROM sys.objects;", "SQL Server", 14, database);
        var owner = new Window { ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
        var history = new QueryHistoryStore(Path.Combine(directory.FullName, "history.json"));
        var historyRecorder = new QueryHistoryRecorder(history, _ => { });
        var queryUi = new WpfQueryExecutionUi(owner);
        var commands = new QueryRunCommands(queryUi, historyRecorder);
        var planCommands = new ExecutionPlanCommands(queryUi);
        var resultCommands = new EditorResultCommands(historyRecorder);
        try
        {
            owner.Show();
            await planCommands.ExplainAsync(editor);
            var estimated = Assert.IsType<ExecutionPlanWindow>(Assert.Single(owner.OwnedWindows.Cast<Window>()));
            Assert.StartsWith("Estimated execution plan", estimated.Title, StringComparison.Ordinal);
            estimated.Close();

            await commands.RunAsync(editor, SqlRunMode.StatementWithStatistics);
            var actual = Assert.IsType<ExecutionPlanWindow>(Assert.Single(owner.OwnedWindows.Cast<Window>()));
            Assert.StartsWith("Actual execution plan", actual.Title, StringComparison.Ordinal);
            Assert.Equal(42, Assert.Single(editor.Results.ActiveResult!.Table.Rows.Cast<DataRow>())[0]);

            editor.Sql.Text = "SELECT TOP (450) ROW_NUMBER() OVER (ORDER BY a.object_id, b.object_id) AS id FROM sys.all_objects a CROSS JOIN sys.all_objects b;";
            await commands.RunAsync(editor, SqlRunMode.Statement);
            var rows = Assert.IsType<DataTable>(editor.Results.ActiveResult?.Table);
            Assert.Equal(QueryResult.PageSize, rows.Rows.Count);
            Assert.True(editor.Results.ActiveResult?.Cursor?.IsOpen);

            await resultCommands.FetchNextAsync(editor);
            Assert.Equal(QueryResult.PageSize * 2, rows.Rows.Count);
            Assert.True(editor.Results.ActiveResult?.Cursor?.IsOpen);

            await resultCommands.FetchAllAsync(editor);
            Assert.Equal(450, rows.Rows.Count);
            Assert.False(editor.Results.ActiveResult?.Cursor?.IsOpen);
            Assert.False(editor.ExecutionState.IsBusy);

            editor.Sql.Text = "SELECT TOP (20000) ROW_NUMBER() OVER (ORDER BY a.object_id, b.object_id) AS id FROM sys.all_objects a CROSS JOIN sys.all_objects b;";
            await commands.RunAsync(editor, SqlRunMode.Statement);
            await resultCommands.FetchAllAsync(editor);
            Assert.Equal(20000, editor.Results.ActiveResult?.Table.Rows.Count);
            Assert.False(editor.Results.ActiveResult?.Cursor?.IsOpen);

            await commands.RunAsync(editor, SqlRunMode.Statement);
            var paged = Assert.IsType<QueryResultsViewModel.DisplayedResult>(editor.Results.ActiveResult);
            Assert.True(paged.Cursor?.IsOpen);

            int exported = 0;
            await foreach (var row in EditorResultCommands.ReadFullResultAsync(paged, CancellationToken.None))
            {
                Assert.Equal((long)++exported, Assert.IsType<long>(row[0]));
            }
            Assert.Equal(20000, exported);
            Assert.Equal(QueryResult.PageSize, paged.Table.Rows.Count);
            Assert.False(paged.Cursor?.IsOpen);

            actual.Close();
            await commands.RunAsync(editor, SqlRunMode.StatementWithStatistics);
            var fullPlan = Assert.IsType<ExecutionPlanWindow>(Assert.Single(owner.OwnedWindows.Cast<Window>()));
            fullPlan.Close();
            Assert.Equal(20000, editor.Results.ActiveResult?.Table.Rows.Count);
            Assert.Contains("all rows fetched", editor.Results.Feedback);

            for (int attempt = 0; attempt < 3; attempt++)
            {
                await commands.RunAsync(editor, SqlRunMode.Statement);
                var page = editor.Results.ActiveResult;
                Assert.NotNull(page);
                Assert.Equal(QueryResult.PageSize, page.Table.Rows.Count);
                var cursor = Assert.IsType<IQueryCursor>(page.Cursor, exactMatch: false);
                Assert.True(cursor.IsOpen);

                editor.Disconnect();

                Assert.False(cursor.IsOpen);
                Assert.Null(editor.Session);
                editor.Connect(new TabConnection(profile, connectionString));
            }
        }
        finally
        {
            owner.Close();
            database.Disconnect();
            directory.Delete(recursive: true);
        }
    });
}
