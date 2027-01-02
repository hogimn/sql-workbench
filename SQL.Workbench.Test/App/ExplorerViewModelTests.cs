using SqlWorkbench.DatabaseProviders;
using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;
using SqlWorkbench.Connections;
using SqlWorkbench.Explorer;
using SqlWorkbench.QueryEditing;
using SqlWorkbench.Workspace;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed partial class WorkbenchSmokeTests
{
    [Fact]
    public Task ExplorerTracksLastExecutedTablesForTheActiveTab() => RunOnUiAsync(async () =>
    {
        var provider = new TestDatabaseProvider();
        var profile = new Profile("Test", "localhost", "14339", "workbench_demo", "demo", Provider: "SQL Server");
        var connection = new TabConnection(profile, "test", provider);
        var firstTab = new TabConnectionState(profile, connection);
        var secondTab = new TabConnectionState(profile, connection);
        var explorer = new ExplorerViewModel();

        await explorer.RefreshAsync(firstTab);
        firstTab.SetLastExecutedObjectReferences(
            [new SqlObjectReference("EMPLOYEES", "HR"), new SqlObjectReference("DEPARTMENTS", "HR")]);
        Assert.Equal(["HR.EMPLOYEES", "HR.DEPARTMENTS"], explorer.QueryObjects.Select(item => item.Label));
        Assert.True(explorer.HasQueryObjects);

        secondTab.SetLastExecutedObjectReferences([new SqlObjectReference("ORDERS", "SALES")]);
        await explorer.RefreshAsync(secondTab);
        Assert.Equal(["SALES.ORDERS"], explorer.QueryObjects.Select(item => item.Label));

        firstTab.SetLastExecutedObjectReferences([new SqlObjectReference("IGNORED", "HR")]);
        Assert.Equal(["SALES.ORDERS"], explorer.QueryObjects.Select(item => item.Label));

        secondTab.SetLastExecutedObjectReferences([]);
        Assert.Empty(explorer.QueryObjects);
        Assert.False(explorer.HasQueryObjects);
    });

    [Fact]
    public Task SelectingLastQueryTableLoadsItsColumnMetadata() => RunOnUiAsync(async () =>
    {
        var provider = new TestDatabaseProvider();
        var profile = new Profile("Test", "localhost", "1521", "FREEPDB1", "demo");
        var connection = new TabConnection(profile, "test", provider);
        var connectionState = new TabConnectionState(profile, connection);
        var explorer = new ExplorerViewModel();
        var metadata = Assert.IsType<TestDatabaseMetadata>(provider.Metadata);
        try
        {
            await explorer.RefreshAsync(connectionState);
            connectionState.SetLastExecutedObjectReferences([new SqlObjectReference("EMPLOYEES", "HR")]);

            explorer.SelectedQueryObject = Assert.Single(explorer.QueryObjects);
            await WaitUntilAsync(() => explorer.Columns.Count == 2);

            Assert.Equal("HR", metadata.LastReadColumnsItem?.Schema);
            Assert.Equal("EMPLOYEES", metadata.LastReadColumnsItem?.Name);
            Assert.Equal("EMPLOYEE_ID", explorer.Columns[0].Name);
            Assert.Equal("NUMBER", explorer.Columns[0].Type);
            Assert.True(explorer.CanPreview);
        }
        finally
        {
            connectionState.Execution.Dispose();
        }
    });

    [Fact]
    public Task SwitchingTabsRestoresSchemasWhenThePickerClearsItsSelection() => RunOnUiAsync(async () =>
    {
        var provider = new TestDatabaseProvider();
        var profile = new Profile("Test", "localhost", "14339", "workbench_demo", "demo", Provider: "SQL Server");
        var connection = new TabConnection(profile, "test", provider);
        var firstTab = new TabConnectionState(profile, connection) { SelectedSchema = "HR" };
        var secondTab = new TabConnectionState(profile, connection) { SelectedSchema = "APP" };
        var explorer = new ExplorerViewModel();
        explorer.Schemas.CollectionChanged += (_, args) =>
        {
            if (args.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset)
            {
                explorer.SelectedSchema = null;
            }
        };

        await explorer.RefreshAsync(firstTab);
        await explorer.RefreshAsync(secondTab);
        Assert.Equal(["APP", "HR"], explorer.Schemas);
        Assert.Equal("APP", explorer.SelectedSchema);

        await explorer.RefreshAsync(firstTab);
        Assert.Equal(["APP", "HR"], explorer.Schemas);
        Assert.Equal("HR", explorer.SelectedSchema);
        Assert.Equal(2, explorer.Objects.Count);
    });

    [Fact]
    public Task ExplorerViewModelLoadsFiltersAndRefreshesMetadataForConnectionState() => RunOnUiAsync(async () =>
    {
        var provider = new TestDatabaseProvider();
        var profile = new Profile("Test", "localhost", "1521", "FREEPDB1", "demo");
        var connection = new TabConnection(profile, "test", provider);
        var connectionState = new TabConnectionState(profile, connection);
        var explorer = new ExplorerViewModel();
        TabConnection? previewConnection = null;
        DatabaseObject? previewObject = null;
        explorer.PreviewRequested += (selectedConnection, item) =>
        {
            previewConnection = selectedConnection;
            previewObject = item;
        };
        try
        {
            await explorer.RefreshAsync(connectionState);

            Assert.Equal(["APP", "HR"], explorer.Schemas);
            Assert.Equal("APP", explorer.SelectedSchema);
            Assert.Equal(2, explorer.Objects.Count);
            Assert.Equal("Connected.", explorer.Status);

            explorer.ObjectFilter = "EMP";
            var selectedObject = Assert.Single(explorer.Objects);
            Assert.Equal("EMPLOYEES", selectedObject.Name);
            explorer.SelectedObject = selectedObject;
            await WaitUntilAsync(() => explorer.Columns.Count == 2);

            Assert.Equal("EMPLOYEE_ID", explorer.Columns[0].Name);
            Assert.True(explorer.CanPreview);
            Assert.True(explorer.CanOpenDetails);
            explorer.PreviewCommand.Execute(null);
            Assert.Same(connection, previewConnection);
            Assert.Same(selectedObject, previewObject);
            Assert.Equal(0, connectionState.MetadataRequests);

            await explorer.RefreshAsync(connectionState);

            Assert.Equal("APP", explorer.SelectedSchema);
            Assert.Equal("EMPLOYEES", Assert.Single(explorer.Objects).Name);
            Assert.Equal(0, connectionState.MetadataRequests);
        }
        finally
        {
            connectionState.Execution.Dispose();
        }
    });

    private sealed class TestDatabaseProvider : IDatabaseProvider
    {
        public string Id => "Oracle";
        public string Name => "Test database";
        public ConnectionFields ConnectionFields => new("1521", "Service name");
        public IDatabaseMetadata Metadata { get; } = new TestDatabaseMetadata();

        public string DefaultSchema(DatabaseConnectionSettings settings) => "APP";
        public string BuildConnectionString(DatabaseConnectionSettings settings, string password) => "test";
        public Task TestConnectionAsync(string connectionString) => Task.CompletedTask;
        public IQuerySession CreateSession(string connectionString) => throw new NotSupportedException();
    }

    private sealed class TestDatabaseMetadata : IDatabaseMetadata
    {
        public DatabaseObject? LastReadColumnsItem { get; private set; }

        public Task<List<string>> ReadSchemasAsync(string connectionString) => Task.FromResult(new List<string> { "APP", "HR" });

        public Task<List<DatabaseObject>> ReadObjectsAsync(string connectionString, string schema) => Task.FromResult(
            new List<DatabaseObject>
            {
                new(schema, "EMPLOYEES", "TABLE"),
                new(schema, "DEPARTMENT_REPORT", "VIEW")
            });

        public Task<List<ColumnInfo>> ReadColumnsAsync(string connectionString, DatabaseObject item)
        {
            LastReadColumnsItem = item;
            return Task.FromResult(new List<ColumnInfo>
            {
                new("EMPLOYEE_ID", "NUMBER", "N", null, 8, 0, null),
                new("NAME", "VARCHAR2", "Y", 100, null, null, null)
            });
        }

        public Task<List<DatabaseObject>> FindCompletionObjectsAsync(string connectionString, string schema, string prefix) =>
            Task.FromResult<List<DatabaseObject>>([]);

        public Task<List<(string Name, string Left, string Right)>> FindJoinColumnsAsync(
            string connectionString, DatabaseObject left, DatabaseObject right) =>
            Task.FromResult<List<(string Name, string Left, string Right)>>([]);
    }
}
