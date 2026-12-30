using SqlWorkbench.DatabaseProvidersTests.QueryExecution;
using System.Globalization;
using System.Data;
using Oracle.ManagedDataAccess.Client;
using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;
using SqlWorkbench.DatabaseProviders.Oracle.QueryExecution.Connections;
using SqlWorkbench.DatabaseProviders.Oracle.QueryExecution.Metadata;
using SqlWorkbench.DatabaseProviders.Oracle.QueryExecution.Plans;
using SqlWorkbench.DatabaseProviders.Oracle.QueryExecution.Queries;
using Xunit;

namespace SqlWorkbench.DatabaseProvidersTests.Oracle.QueryExecution;

public sealed class OracleSessionTests
{
    private static string ConnectionString =>
        OracleConnectionStrings.BuildDirect("127.0.0.1", "15219", "FREEPDB1", "WORKBENCH_DEMO", "WorkbenchDemo123");

    [OracleDemoFact]
    public async Task RecoversAfterClosingAConnectionWithPendingChanges()
    {
        using var observer = new OracleConnection(ConnectionString);
        var connection = new OracleConnection(ConnectionString);
        using var session = new OracleSession(connection);

        await SqlWorkbench.DatabaseProvidersTests.QueryExecution.ConnectionRecoveryChecks
            .RecoversAfterClosingAConnectionWithPendingChanges(connection, observer, session);
    }
    [OracleDemoFact]
    public async Task CommitReplyCanBeLostAfterTheServerCommits()
    {
        await using var wire = new DatabaseWire(15219);
        using var observer = new OracleConnection(ConnectionString);
        using var session = new OracleSession(ConnectionString.Replace("15219", wire.Port.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));

        await ConnectionRecoveryChecks.CommitReplyCanBeLostAfterTheServerCommits(wire, observer, session);
    }
    [OracleDemoFact]
    public async Task ReadInterruptionReleasesTheSession()
    {
        await using var wire = new DatabaseWire(15219);
        string connectionString = ConnectionString;
        using var interrupted = new OracleSession(connectionString.Replace("15219", wire.Port.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));
        using var replacement = new OracleSession(connectionString);

        await ConnectionRecoveryChecks.ReadInterruptionReleasesTheSession(wire, interrupted, replacement, "SELECT 42 FROM dual");
    }
    [OracleDemoFact]
    public async Task PagingInterruptionClosesTheResultCursor()
    {
        await using var wire = new DatabaseWire(15219);
        string connectionString = ConnectionString;
        using var session = new OracleSession(connectionString.Replace("15219", wire.Port.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));

        await ConnectionRecoveryChecks.PagingInterruptionClosesTheResultCursor(wire, session, "SELECT RPAD('X', 2000, 'X') FROM dual CONNECT BY LEVEL <= 20000");
    }
    [Theory]
    [InlineData(SqlOperation.Commit)]
    [InlineData(SqlOperation.Rollback)]
    public async Task FinishesTransactionStatementWithoutOpeningConnection(SqlOperation operation)
    {
        using var session = new OracleSession(ConnectionString);

        var result = await session.ExecuteAsync(new SqlStatement(operation.ToString(), operation), [], CancellationToken.None);

        Assert.Null(result.Rows);
        Assert.False(session.HasChanges);
    }

    [OracleDemoFact]
    public async Task PagedResultsKeepCursorsAndReturnEveryRowOnce()
    {
        using var session = new OracleSession(ConnectionString);
        const string pagingSql = "SELECT LEVEL AS id FROM dual CONNECT BY LEVEL <= 1205 ORDER BY DBMS_RANDOM.VALUE";
        var first = await session.ExecuteAsync(new SqlStatement(pagingSql, SqlOperation.Read), [], CancellationToken.None);
        Assert.True(first.Rows?.Rows.Count == 200 && first.Cursor?.IsOpen == true, "First page contains 200 rows and retains its cursor.");
        using DataTable firstRows = first.Rows!;
        using OracleResultCursor cursor = Assert.IsType<OracleResultCursor>(first.Cursor);
        var ids = firstRows.Rows.Cast<DataRow>().Select(row => Convert.ToInt32(row[0], CultureInfo.InvariantCulture)).ToList();
        var other = await session.ExecuteAsync(new SqlStatement("SELECT LEVEL FROM dual CONNECT BY LEVEL <= 500", SqlOperation.Read), [],
            CancellationToken.None);
        using DataTable otherRows = other.Rows!;
        using OracleResultCursor otherCursor = Assert.IsType<OracleResultCursor>(other.Cursor);
        while (cursor.IsOpen)
        {
            var next = await OracleSession.FetchNextAsync(cursor, fetchAll: false, CancellationToken.None);
            using var rows = next.Rows!;
            ids.AddRange(rows.Rows.Cast<DataRow>().Select(row => Convert.ToInt32(row[0], CultureInfo.InvariantCulture)));
        }
        Assert.True(ids.Count == 1205 && ids.Distinct().Count() == 1205 && otherCursor.IsOpen,
            "Paging reads every row once even with a random order and another open cursor.");
    }

    [OracleDemoTheory]
    [InlineData(0, 0, null)]
    [InlineData(199, 199, null)]
    [InlineData(200, 200, 0)]
    [InlineData(201, 200, 1)]
    public async Task FirstAndSecondPagesRespectTheRowLimit(int total, int firstCount, int? nextCount)
    {
        using var session = new OracleSession(ConnectionString);
        var first = await session.ExecuteAsync(
            new SqlStatement($"SELECT LEVEL AS id FROM dual WHERE LEVEL <= {total} CONNECT BY LEVEL <= 201 ORDER BY id", SqlOperation.Read),
            [], CancellationToken.None);

        using var firstRows = first.Rows!;
        Assert.Equal(firstCount, firstRows.Rows.Count);
        Assert.Equal(nextCount.HasValue, first.ReachedRowLimit);
        if (nextCount is not { } expected)
        {
            Assert.Null(first.Cursor);
            return;
        }

        using var cursor = Assert.IsType<OracleResultCursor>(first.Cursor);
        var next = await OracleSession.FetchNextAsync(cursor, fetchAll: false, CancellationToken.None);
        using var nextRows = next.Rows!;
        Assert.Equal(expected, nextRows.Rows.Count);
        Assert.False(next.ReachedRowLimit);
        Assert.False(cursor.IsOpen);
        if (expected == 1)
        {
            Assert.Equal(201, Convert.ToInt32(nextRows.Rows[0][0], CultureInfo.InvariantCulture));
        }
    }

    [OracleDemoFact]
    public async Task CanceledFetchReleasesTheTabForAnotherQuery()
    {
        using var session = new OracleSession(ConnectionString);
        var first = await session.ExecuteAsync(
            new SqlStatement("SELECT LEVEL AS id FROM dual CONNECT BY LEVEL <= 500", SqlOperation.Read),
            [], CancellationToken.None);
        using var firstRows = first.Rows!;
        using var cursor = Assert.IsType<OracleResultCursor>(first.Cursor);

        using var operation = new CancellationTokenSource();
        operation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            OracleSession.FetchNextAsync(cursor, fetchAll: false, operation.Token));

        Assert.False(cursor.IsOpen);
        var restarted = await session.ExecuteAsync(
            new SqlStatement("SELECT 42 FROM dual", SqlOperation.Read), [], CancellationToken.None);
        using var restartedRows = restarted.Rows!;
        Assert.Equal(42, Convert.ToInt32(Assert.Single(restartedRows.Rows.Cast<DataRow>())[0], CultureInfo.InvariantCulture));
    }

    [OracleDemoFact]
    public async Task TabsCommitAndDisposeOnlyTheirOwnTransactions()
    {
        string table = $"WB_TABS_{Guid.NewGuid():N}"[..24].ToUpperInvariant();
        using var observer = new OracleConnection(ConnectionString);
        await observer.OpenAsync();
        using var command = observer.CreateCommand();
        command.CommandText = $"CREATE TABLE {table} (id NUMBER PRIMARY KEY, item_value NUMBER)";
        await command.ExecuteNonQueryAsync();
        try
        {
            command.CommandText = $"INSERT INTO {table} SELECT LEVEL, 10 FROM dual CONNECT BY LEVEL <= 2";
            Assert.Equal(2, await command.ExecuteNonQueryAsync());

            using var firstSession = new OracleSession(ConnectionString);
            using var secondSession = new OracleSession(ConnectionString);
            Assert.NotSame(firstSession, secondSession);

            await UpdateAsync(firstSession, id: 1, value: 20);
            await UpdateAsync(secondSession, id: 2, value: 30);
            await firstSession.FinishAsync(commit: true);

            Assert.False(firstSession.HasChanges);
            Assert.True(secondSession.HasChanges);
            Assert.Equal(20, await ReadAsync(1));
            Assert.Equal(10, await ReadAsync(2));

            secondSession.Dispose();
            Assert.Equal(10, await ReadAsync(2));

            async Task UpdateAsync(OracleSession session, int id, int value)
            {
                var result = await session.ExecuteAsync(
                    new SqlStatement($"UPDATE {table} SET item_value = {value} WHERE id = {id}", SqlOperation.Write),
                    [], CancellationToken.None);
                Assert.Equal(1, result.AffectedRows);
            }

            async Task<int> ReadAsync(int id)
            {
                command.CommandText = $"SELECT item_value FROM {table} WHERE id = {id}";
                return Convert.ToInt32(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            }
        }
        finally
        {
            command.CommandText = $"DROP TABLE {table} PURGE";
            await command.ExecuteNonQueryAsync();
        }
    }

    [OracleDemoFact]
    public async Task FetchWithStatisticsRetainsAllRows()
    {
        using var session = new OracleSession(ConnectionString);
        const string sql = "SELECT LEVEL AS id FROM dual CONNECT BY LEVEL <= 20000 ORDER BY id";
        var complete = await session.ExecuteWithPlanAsync(new SqlStatement(sql, SqlOperation.Read), [], CancellationToken.None);
        using var results = Assert.IsType<DataTable>(complete.Rows);
        Assert.Equal(20000, results.Rows.Count);
        Assert.Equal(15000, Convert.ToInt32(results.Rows[14999][0], CultureInfo.InvariantCulture));
        Assert.Null(complete.Cursor);
        if (Environment.GetEnvironmentVariable("SQL_WORKBENCH_CHECK_PLAN") == "1")
        {
            Assert.True(complete.Plan is { IsActual: true } plan && plan.Roots.Any(step => step.ActualRows == 20000),
                complete.PlanFeedback ?? "Oracle actual plan must report the full fetch.");
        }
    }
    [OracleDemoFact]
    public async Task CommitAndRollbackControlVisibilityFromAnotherConnection()
    {
        string table = $"WB_TX_{Guid.NewGuid():N}"[..24].ToUpperInvariant();
        using var observer = new OracleConnection(ConnectionString);
        await observer.OpenAsync();
        using var command = observer.CreateCommand();
        command.CommandText = $"CREATE TABLE {table} (id NUMBER, item_value NUMBER)";
        await command.ExecuteNonQueryAsync();
        try
        {
            command.CommandText = $"INSERT INTO {table} VALUES (1, 10)";
            await command.ExecuteNonQueryAsync();
            command.CommandText = $"SELECT item_value FROM {table} WHERE id = 1";

            using var session = new OracleSession(ConnectionString);
            var reader = await session.ExecuteAsync(
                new SqlStatement("SELECT LEVEL FROM dual CONNECT BY LEVEL <= 500", SqlOperation.Read), [], CancellationToken.None);
            using var rows = reader.Rows!;
            using var cursor = reader.Cursor!;
            Assert.True(cursor.IsOpen);

            await ChangeValueAsync(20);
            Assert.Equal(10, Convert.ToInt32(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture));
            await session.FinishAsync(commit: false);
            Assert.False(cursor.IsOpen);
            Assert.False(session.HasChanges);
            Assert.Equal(0, session.PendingStatements);
            Assert.Equal(10, Convert.ToInt32(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture));

            await ChangeValueAsync(30);
            Assert.Equal(10, Convert.ToInt32(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture));
            await session.FinishAsync(commit: true);
            Assert.False(session.HasChanges);
            Assert.Equal(30, Convert.ToInt32(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture));

            async Task ChangeValueAsync(int value)
            {
                var result = await session.ExecuteAsync(
                    new SqlStatement($"UPDATE {table} SET item_value = {value} WHERE id = 1", SqlOperation.Write),
                    [], CancellationToken.None);
                Assert.Equal(1, result.AffectedRows);
                Assert.Equal(1, session.PendingStatements);
                Assert.True(session.HasChanges);
            }
        }
        finally
        {
            command.CommandText = $"DROP TABLE {table} PURGE";
            await command.ExecuteNonQueryAsync();
        }
    }

    [OracleDemoFact]
    public async Task ExplorerReadsColumnsKeysIndexesAndJoinDirection()
    {
        var metadata = new OracleMetadata();
        var employees = new DatabaseObject("WORKBENCH_DEMO", "EMPLOYEES", "TABLE");
        var departments = new DatabaseObject("WORKBENCH_DEMO", "DEPARTMENTS", "TABLE");

        var columns = await metadata.ReadColumnsAsync(ConnectionString, employees);
        Assert.Contains(columns, column => column is { Name: "SALARY", Precision: 10, Scale: 2 });
        Assert.Contains(columns, column => column.Name == "FULL_NAME" && column.CharacterLength > 0);
        var constraints = await metadata.ReadConstraintsAsync(ConnectionString, employees);
        Assert.Contains(constraints, constraint => constraint is { Type: "Primary key", Column: "EMPLOYEE_ID" });
        Assert.Contains(constraints, constraint => constraint is { Type: "Foreign key", ReferencedConstraint: "PK_DEPARTMENTS" });
        var indexes = await metadata.ReadIndexesAsync(ConnectionString, employees);
        Assert.Contains(indexes, index => index is { Name: "IX_EMPLOYEES_DEPARTMENT", Position: 2, Direction: "DESC" });
        var completions = await metadata.FindCompletionObjectsAsync(ConnectionString, employees.Schema, "emp");
        Assert.Contains(employees, completions);
        Assert.All(completions, item => Assert.StartsWith("EMP", item.Name, StringComparison.Ordinal));
        var joins = await metadata.FindJoinColumnsAsync(ConnectionString, employees, departments);
        Assert.Equal(("WORKBENCH_DEMO.FK_EMPLOYEE_DEPARTMENT", "DEPARTMENT_ID", "DEPARTMENT_ID"), Assert.Single(joins));
        var reverse = await metadata.FindJoinColumnsAsync(ConnectionString, departments, employees);
        Assert.Equal(Assert.Single(joins), Assert.Single(reverse));
    }

    [OracleDemoFact]
    public async Task BoundNumberDateAndTextRoundTripWithoutChangingTheirTypes()
    {
        using var session = new OracleSession(ConnectionString);
        var date = new DateTime(2025, 9, 23);
        var statement = new SqlStatement("SELECT :numeric_value, :date_value, :text_value FROM dual", SqlOperation.Read);
        QueryParameter[] binds =
        [
            new("text_value", SqlWorkbench.DatabaseProviders.QueryExecution.Queries.BindValueKind.Text, "O'Reilly"),
            new("numeric_value", SqlWorkbench.DatabaseProviders.QueryExecution.Queries.BindValueKind.Number, 12.5m),
            new("date_value", SqlWorkbench.DatabaseProviders.QueryExecution.Queries.BindValueKind.Date, date)
        ];
        var result = await session.ExecuteAsync(statement, binds, CancellationToken.None);
        using var rows = result.Rows!;
        var row = Assert.Single(rows.Rows.Cast<DataRow>());
        Assert.Equal(12.5m, row[0]);
        Assert.Equal(date, row[1]);
        Assert.Equal("O'Reilly", row[2]);
    }

    [OracleDemoFact]
    public async Task EstimatedPlanIncludesTheAccessedTableAndOracleText()
    {
        var plan = await OracleExecutionPlans.ReadAsync(ConnectionString,
            "SELECT employee_id FROM employees WHERE employee_id = 1", CancellationToken.None);

        Assert.NotEmpty(plan.Roots);
        Assert.Contains("EMPLOYEES", plan.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("SELECT STATEMENT", plan.Text, StringComparison.OrdinalIgnoreCase);
    }

    [OracleDemoFact]
    public async Task SchemaDefinitionAppliesImmediatelyButCannotCommitPendingDml()
    {
        string table = $"WB_DDL_{Guid.NewGuid():N}"[..24].ToUpperInvariant();
        using var session = new OracleSession(ConnectionString);
        using var observer = new OracleConnection(ConnectionString);
        await observer.OpenAsync();
        using var command = observer.CreateCommand();
        await ExecuteAsync($"CREATE TABLE {table} (id NUMBER)", SqlOperation.SchemaDefinition);
        try
        {
            await ExecuteAsync($"INSERT INTO {table} VALUES (1)", SqlOperation.Write);
            var blocked = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                ExecuteAsync($"ALTER TABLE {table} ADD note VARCHAR2(20)", SqlOperation.SchemaDefinition));
            Assert.Contains("pending changes", blocked.Message, StringComparison.Ordinal);
            Assert.Equal(1, session.PendingStatements);
            command.CommandText = $"SELECT COUNT(*) FROM {table}";
            Assert.Equal(0, Convert.ToInt32(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture));

            await ExecuteAsync("ROLLBACK", SqlOperation.Rollback);
            await ExecuteAsync($"ALTER TABLE {table} ADD note VARCHAR2(20)", SqlOperation.SchemaDefinition);
            await ExecuteAsync($"INSERT INTO {table} (id, note) VALUES (2, 'committed')", SqlOperation.Write);
            await ExecuteAsync("COMMIT", SqlOperation.Commit);
            Assert.Equal(1, Convert.ToInt32(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture));

            var truncated = await ExecuteAsync($"TRUNCATE TABLE {table}", SqlOperation.SchemaDefinition);
            Assert.Null(truncated.AffectedRows);
            Assert.False(session.HasChanges);
            await ExecuteAsync("ROLLBACK", SqlOperation.Rollback);
            Assert.Equal(0, Convert.ToInt32(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture));
        }
        finally
        {
            await session.FinishAsync(commit: false);
            await ExecuteAsync($"DROP TABLE {table} PURGE", SqlOperation.SchemaDefinition);
        }

        command.CommandText = $"SELECT COUNT(*) FROM user_tables WHERE table_name = '{table}'";
        Assert.Equal(0, Convert.ToInt32(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture));

        Task<QueryResult> ExecuteAsync(string sql, SqlOperation operation) =>
            session.ExecuteAsync(new SqlStatement(sql, operation), [], CancellationToken.None);
    }

    [OracleDemoFact]
    public async Task PrivilegeChangesRespectPendingDml()
    {
        string table = $"WB_DCL_{Guid.NewGuid():N}"[..24].ToUpperInvariant();
        using var setup = new OracleConnection(ConnectionString);
        await setup.OpenAsync();
        using var command = setup.CreateCommand();
        command.CommandText = $"CREATE TABLE {table} (id NUMBER)";
        await command.ExecuteNonQueryAsync();
        try
        {
            using var session = new OracleSession(ConnectionString);
            var grant = new SqlStatement($"GRANT SELECT ON {table} TO CONNECT;", SqlOperation.AccessControl);
            var revoke = new SqlStatement($"REVOKE SELECT ON {table} FROM CONNECT;", SqlOperation.AccessControl);
            command.CommandText = $"SELECT COUNT(*) FROM user_tab_privs_made WHERE table_name = '{table}' AND grantee = 'CONNECT' AND privilege = 'SELECT'";

            await session.ExecuteAsync(new SqlStatement($"INSERT INTO {table} VALUES (1)", SqlOperation.Write), [], CancellationToken.None);
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                session.ExecuteAsync(grant, [], CancellationToken.None));
            Assert.Contains("pending changes", error.Message, StringComparison.Ordinal);
            Assert.True(session.HasChanges && session.PendingStatements == 1, "Rejected GRANT preserves the transaction.");
            Assert.True(Convert.ToInt32(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture) == 0, "Rejected GRANT did not change permissions.");
            await session.FinishAsync(commit: false);

            await session.ExecuteAsync(grant, [], CancellationToken.None);
            Assert.True(!session.HasChanges && Convert.ToInt32(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture) == 1,
                "GRANT takes effect without leaving a pending transaction.");
            await session.ExecuteAsync(revoke, [], CancellationToken.None);
            Assert.True(!session.HasChanges && Convert.ToInt32(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture) == 0,
                "REVOKE removes the privilege without leaving a pending transaction.");
        }
        finally
        {
            command.CommandText = $"DROP TABLE {table} PURGE";
            await command.ExecuteNonQueryAsync();
        }
    }
}

internal sealed class OracleDemoFactAttribute : FactAttribute
{
    public OracleDemoFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("SQL_WORKBENCH_ORACLE_DEMO") != "1")
        {
            Skip = "Set SQL_WORKBENCH_ORACLE_DEMO=1 to run tests against the local Oracle demo.";
        }
    }
}

internal sealed class OracleDemoTheoryAttribute : TheoryAttribute
{
    public OracleDemoTheoryAttribute()
    {
        if (Environment.GetEnvironmentVariable("SQL_WORKBENCH_ORACLE_DEMO") != "1")
        {
            Skip = "Set SQL_WORKBENCH_ORACLE_DEMO=1 to run tests against the local Oracle demo.";
        }
    }
}
