using SqlWorkbench.DatabaseProvidersTests.QueryExecution;
using System.Globalization;
using Microsoft.Data.SqlClient;
using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;
using SqlWorkbench.DatabaseProviders.SqlServer.QueryExecution.Connections;
using SqlWorkbench.DatabaseProviders.SqlServer.QueryExecution.Metadata;
using SqlWorkbench.DatabaseProviders.SqlServer.QueryExecution.Plans;
using SqlWorkbench.DatabaseProviders.SqlServer.QueryExecution.Queries;
using Xunit;

namespace SqlWorkbench.DatabaseProvidersTests.SqlServer.QueryExecution;

public sealed class SqlServerSessionTests
{
    [SqlServerFact]
    public async Task RecoversAfterClosingAConnectionWithPendingChanges()
    {
        using var observer = new SqlConnection(Environment.GetEnvironmentVariable("SQL_WORKBENCH_SQLSERVER_CONNECTION")!);
        var connection = new SqlConnection(Environment.GetEnvironmentVariable("SQL_WORKBENCH_SQLSERVER_CONNECTION")!);
        using var session = new SqlServerSession(connection);

        await SqlWorkbench.DatabaseProvidersTests.QueryExecution.ConnectionRecoveryChecks
            .RecoversAfterClosingAConnectionWithPendingChanges(connection, observer, session);
    }
    [SqlServerDemoFact]
    public async Task CommitReplyCanBeLostAfterTheServerCommits()
    {
        await using var wire = new DatabaseWire(14339);
        using var observer = new SqlConnection(Environment.GetEnvironmentVariable("SQL_WORKBENCH_SQLSERVER_CONNECTION")!);
        using var session = new SqlServerSession(new SqlConnectionStringBuilder(observer.ConnectionString) { DataSource = $"127.0.0.1,{wire.Port}", ConnectRetryCount = 0, Pooling = false }.ConnectionString);

        await ConnectionRecoveryChecks.CommitReplyCanBeLostAfterTheServerCommits(wire, observer, session);
    }
    [SqlServerDemoFact]
    public async Task ReadInterruptionReleasesTheSession()
    {
        await using var wire = new DatabaseWire(14339);
        string connectionString = Environment.GetEnvironmentVariable("SQL_WORKBENCH_SQLSERVER_CONNECTION")!;
        using var interrupted = new SqlServerSession(new SqlConnectionStringBuilder(connectionString) { DataSource = $"127.0.0.1,{wire.Port}", ConnectRetryCount = 0, Pooling = false }.ConnectionString);
        using var replacement = new SqlServerSession(connectionString);

        await ConnectionRecoveryChecks.ReadInterruptionReleasesTheSession(wire, interrupted, replacement, "SELECT 42");
    }
    [SqlServerDemoFact]
    public async Task PagingInterruptionClosesTheResultCursor()
    {
        await using var wire = new DatabaseWire(14339);
        string connectionString = Environment.GetEnvironmentVariable("SQL_WORKBENCH_SQLSERVER_CONNECTION")!;
        using var session = new SqlServerSession(new SqlConnectionStringBuilder(connectionString) { DataSource = $"127.0.0.1,{wire.Port}", ConnectRetryCount = 0, Pooling = false }.ConnectionString);

        await ConnectionRecoveryChecks.PagingInterruptionClosesTheResultCursor(wire, session, "SELECT TOP (20000) REPLICATE('X', 2000) FROM sys.all_objects a CROSS JOIN sys.all_objects b");
    }
    [Theory]
    [InlineData(SqlOperation.Commit)]
    [InlineData(SqlOperation.Rollback)]
    public async Task FinishesTransactionStatementWithoutOpeningConnection(SqlOperation operation)
    {
        using var session = new SqlServerSession("Server=localhost;Database=master;User Id=demo;Password=secret;TrustServerCertificate=True");

        var result = await session.ExecuteAsync(new SqlStatement(operation.ToString(), operation), [], CancellationToken.None);

        Assert.Null(result.Rows);
        Assert.False(session.HasChanges);
    }

    [Fact]
    public void RequiresEncryptionAndValidatesTheCertificateUnlessExplicitlyTrusted()
    {
        var settings = new SqlConnectionStringBuilder(SqlServerConnectionStrings.Build(
            "localhost", "14339", "master", "demo", "password;with=separators", trustServerCertificate: false));

        Assert.Equal(SqlConnectionEncryptOption.Mandatory, settings.Encrypt);
        Assert.False(settings.TrustServerCertificate);
        Assert.Equal("password;with=separators", settings.Password);
        Assert.Equal("tcp:localhost,14339", settings.DataSource);
    }

    [SqlServerFact]
    public async Task PagesResultsAndReadsSchemaMetadata()
    {
        string connectionString = Environment.GetEnvironmentVariable("SQL_WORKBENCH_SQLSERVER_CONNECTION")!;
        using var session = new SqlServerSession(connectionString);
        const string sql = "SELECT TOP (205) ROW_NUMBER() OVER (ORDER BY a.object_id, b.object_id) AS id FROM sys.all_objects a CROSS JOIN sys.all_objects b;";
        var statement = new SqlStatement(sql, SqlOperation.Read);
        var first = await session.ExecuteAsync(statement, [], CancellationToken.None);
        using var firstRows = first.Rows!;
        using var cursor = Assert.IsType<IQueryCursor>(first.Cursor, exactMatch: false);
        Assert.Equal(QueryResult.PageSize, firstRows.Rows.Count);

        var next = await cursor.ReadPageAsync(fetchAll: false, CancellationToken.None);
        using var nextRows = next.Rows!;
        Assert.Equal(5, nextRows.Rows.Count);
        Assert.False(cursor.IsOpen);
        Assert.Equal(205, Convert.ToInt32(nextRows.Rows[4][0], CultureInfo.InvariantCulture));
        string tableName = $"WorkbenchTest_{Guid.NewGuid():N}";
        string childName = tableName + "_Child";
        string indexName = childName + "_IX";
        using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = $"CREATE TABLE dbo.[{tableName}] (id int PRIMARY KEY)";
        await command.ExecuteNonQueryAsync();
        var metadata = new SqlServerMetadata();
        try
        {
            command.CommandText = $"CREATE TABLE dbo.[{childName}] (parent_id int REFERENCES dbo.[{tableName}](id), item_status nvarchar(10) CHECK (item_status <> N''))";
            await command.ExecuteNonQueryAsync();
            command.CommandText = $"CREATE INDEX [{indexName}] ON dbo.[{childName}] (parent_id DESC)";
            await command.ExecuteNonQueryAsync();
            Assert.Contains("dbo", await metadata.ReadSchemasAsync(connectionString));
            var objects = await metadata.ReadObjectsAsync(connectionString, "dbo");
            var table = Assert.Single(objects, item => item.Name == tableName);
            Assert.Contains(await metadata.ReadConstraintsAsync(connectionString, table),
                constraint => constraint is { Type: "Primary key", Column: "id", Status: "Enabled" });
            var column = Assert.Single(await metadata.ReadColumnsAsync(connectionString, table));
            Assert.Equal("id", column.Name);
            var unqualified = table with { Schema = "" };
            Assert.Equal(column, Assert.Single(await metadata.ReadColumnsAsync(connectionString, unqualified)));
            var child = Assert.Single(objects, item => item.Name == childName);
            var (_, left, right) = Assert.Single(await metadata.FindJoinColumnsAsync(connectionString, unqualified, child));
            Assert.Equal("id", left);
            Assert.Equal("parent_id", right);
            var childConstraints = await metadata.ReadConstraintsAsync(connectionString, child);
            Assert.Contains(childConstraints, constraint =>
                constraint is { Type: "Foreign key", Column: "parent_id", ReferencedOwner: "dbo", Status: "Enabled" });
            Assert.Contains(childConstraints, constraint =>
                constraint is { Type: "Check", Column: "item_status", Status: "Enabled" });
            Assert.Contains(await metadata.ReadIndexesAsync(connectionString, child), index =>
                index.Name == indexName && index.Column == "parent_id" && index.Direction == "DESC" &&
                index.Uniqueness == "Nonunique");
            Assert.Equal(childName, Assert.Single(await metadata.FindCompletionObjectsAsync(
                connectionString, "dbo", childName)).Name);
        }
        finally
        {
            command.CommandText = $"DROP TABLE IF EXISTS dbo.[{childName}]; DROP TABLE dbo.[{tableName}];";
            await command.ExecuteNonQueryAsync();
        }
    }

    [SqlServerFact]
    public async Task ReadsAnEstimatedPlanWithoutExecutingTheQuery()
    {
        string connectionString = Environment.GetEnvironmentVariable("SQL_WORKBENCH_SQLSERVER_CONNECTION")!;
        var plan = await SqlServerExecutionPlans.ReadEstimatedAsync(connectionString,
            "SELECT 1 / 0 AS value FROM sys.objects;", CancellationToken.None);

        Assert.False(plan.IsActual);
        Assert.NotEmpty(plan.Roots);
        Assert.Contains("ShowPlanXML", plan.Text, StringComparison.Ordinal);
    }

    [SqlServerFact]
    public async Task ReadsActualPlanAndAllRowsInTheCurrentSession()
    {
        string connectionString = Environment.GetEnvironmentVariable("SQL_WORKBENCH_SQLSERVER_CONNECTION")!;
        using var session = new SqlServerSession(connectionString);
        await session.ExecuteAsync(new SqlStatement("CREATE TABLE #plan_rows (id int)", SqlOperation.SchemaDefinition), [], CancellationToken.None);
        Assert.False(session.HasChanges);
        await session.ExecuteAsync(new SqlStatement(
            "INSERT INTO #plan_rows SELECT TOP (205) 1 FROM sys.all_objects", SqlOperation.Write), [], CancellationToken.None);

        var statement = new SqlStatement("SELECT id FROM #plan_rows WHERE id = @id;", SqlOperation.Read);
        var result = await session.ExecuteWithPlanAsync(statement, [new QueryParameter("@id", BindValueKind.Number, 1m)], CancellationToken.None);
        using var rows = result.Rows!;
        Assert.Equal(205, rows.Rows.Count);
        Assert.Null(result.Cursor);
        var plan = Assert.IsType<SqlWorkbench.DatabaseProviders.QueryExecution.Plans.ExecutionPlan>(result.Plan);
        Assert.True(plan.IsActual);
        Assert.Contains(plan.Roots, step => step.ActualRows == 205);
        Assert.True(session.HasChanges);

        await session.FinishAsync(commit: false);
        var next = await session.ExecuteAsync(new SqlStatement("SELECT COUNT(*) FROM #plan_rows;", SqlOperation.Read), [], CancellationToken.None);
        using var remaining = next.Rows!;
        Assert.Equal(0, remaining.Rows[0][0]);
    }

    [SqlServerFact]
    public async Task BindsParametersAndRollsBackADataChange()
    {
        string connectionString = Environment.GetEnvironmentVariable("SQL_WORKBENCH_SQLSERVER_CONNECTION")!;
        using var session = new SqlServerSession(connectionString);
        await session.ExecuteAsync(new SqlStatement("CREATE TABLE #workbench_rollback (id int)", SqlOperation.SchemaDefinition), [], CancellationToken.None);
        Assert.False(session.HasChanges);
        var insert = new SqlStatement("INSERT INTO #workbench_rollback VALUES (@id)", SqlOperation.Write);
        await session.ExecuteAsync(insert, [new QueryParameter("@id", BindValueKind.Number, 42m)], CancellationToken.None);
        Assert.True(session.HasChanges);

        await session.FinishAsync(commit: false);
        var result = await session.ExecuteAsync(new SqlStatement("SELECT count(*) FROM #workbench_rollback", SqlOperation.Read), [], CancellationToken.None);
        using var rows = result.Rows!;
        Assert.Equal(0, Convert.ToInt32(rows.Rows[0][0], CultureInfo.InvariantCulture));
        Assert.False(session.HasChanges);
    }

    [SqlServerFact]
    public async Task RequiresPendingChangesToBeFinishedBeforeDdl()
    {
        string connectionString = Environment.GetEnvironmentVariable("SQL_WORKBENCH_SQLSERVER_CONNECTION")!;
        using var session = new SqlServerSession(connectionString);
        string tableName = $"#workbench_ddl_{Guid.NewGuid():N}";

        await session.ExecuteAsync(new SqlStatement($"CREATE TABLE {tableName} (id int)", SqlOperation.SchemaDefinition), [], CancellationToken.None);
        await session.ExecuteAsync(new SqlStatement($"INSERT INTO {tableName} VALUES (1)", SqlOperation.Write), [], CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            session.ExecuteAsync(new SqlStatement("CREATE TABLE #workbench_ddl_blocked (id int)", SqlOperation.SchemaDefinition),
                [], CancellationToken.None));
        Assert.True(session.HasChanges);
        await session.FinishAsync(commit: false);
    }

    [SqlServerDemoFact]
    public async Task ReadsTheSeededDemoSchemaAndRows()
    {
        string connectionString = Environment.GetEnvironmentVariable("SQL_WORKBENCH_SQLSERVER_CONNECTION")!;
        var metadata = new SqlServerMetadata();
        Assert.Contains("workbench_demo", await metadata.ReadSchemasAsync(connectionString));

        var objects = await metadata.ReadObjectsAsync(connectionString, "workbench_demo");
        Assert.Contains(objects, item => item.Name == "employees" && item.Type == "TABLE");
        Assert.Contains(objects, item => item.Name == "department_summary" && item.Type == "VIEW");

        using var session = new SqlServerSession(connectionString);
        var result = await session.ExecuteAsync(
            new SqlStatement("SELECT COUNT(*) AS total FROM workbench_demo.activity_log", SqlOperation.Read), [],
            CancellationToken.None);
        using var rows = result.Rows!;
        Assert.Equal(1205, Convert.ToInt32(rows.Rows[0][0], CultureInfo.InvariantCulture));
    }
}

internal sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SQL_WORKBENCH_SQLSERVER_CONNECTION")))
        {
            Skip = "Set SQL_WORKBENCH_SQLSERVER_CONNECTION to run the SQL Server integration tests.";
        }
    }
}

internal sealed class SqlServerDemoFactAttribute : FactAttribute
{
    public SqlServerDemoFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("SQL_WORKBENCH_SQLSERVER_DEMO") != "1")
        {
            Skip = "Start the local SQL Server demo to verify its seeded objects and rows.";
        }
    }
}
