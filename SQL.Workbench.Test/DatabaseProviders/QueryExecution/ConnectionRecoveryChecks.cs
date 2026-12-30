using System.Data;
using System.Data.Common;
using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;
using Xunit;

namespace SqlWorkbench.DatabaseProvidersTests.QueryExecution;

internal static class ConnectionRecoveryChecks
{
    public static async Task RecoversAfterClosingAConnectionWithPendingChanges(
        DbConnection connection, DbConnection observer, IQuerySession session)
    {
        string table = $"WB_RECOVERY_{Guid.NewGuid():N}"[..27];
        await observer.OpenAsync();
        using var command = observer.CreateCommand();
        command.CommandText = $"CREATE TABLE {table} (ID INT NOT NULL)";
        await command.ExecuteNonQueryAsync();

        try
        {
            var insert = new SqlStatement($"INSERT INTO {table} (ID) VALUES (1)", SqlOperation.Write);
            var read = new SqlStatement($"SELECT COUNT(*) FROM {table}", SqlOperation.Read);
            await session.ExecuteAsync(insert, [], CancellationToken.None);
            Assert.True(session.HasChanges);

            await connection.CloseAsync();

            await Assert.ThrowsAsync<InvalidOperationException>(() => session.ExecuteAsync(read, [], CancellationToken.None));
            await Assert.ThrowsAsync<InvalidOperationException>(() => session.FinishAsync(commit: true));
            Assert.Equal(ConnectionState.Closed, connection.State);
            Assert.True(session.HasChanges);

            await session.FinishAsync(commit: false);

            Assert.True(session.LastRollbackWasLocal);
            Assert.False(session.HasChanges);
            var result = await session.ExecuteAsync(read, [], CancellationToken.None);
            using var rows = Assert.IsType<DataTable>(result.Rows);
            Assert.Equal("0", Convert.ToString(Assert.Single(rows.Rows.Cast<DataRow>())[0],
                System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal(ConnectionState.Open, connection.State);
        }
        finally
        {
            await connection.CloseAsync();
            command.CommandText = $"DROP TABLE {table}";
            await command.ExecuteNonQueryAsync();
        }
    }

    public static async Task CommitReplyCanBeLostAfterTheServerCommits(
        DatabaseWire wire, DbConnection observer, IQuerySession session)
    {
        string table = $"WB_COMMIT_{Guid.NewGuid():N}"[..27];
        await observer.OpenAsync();
        using var command = observer.CreateCommand();
        command.CommandText = $"CREATE TABLE {table} (ID INT NOT NULL)";
        await command.ExecuteNonQueryAsync();

        try
        {
            var insert = new SqlStatement($"INSERT INTO {table} (ID) VALUES (1)", SqlOperation.Write);
            await session.ExecuteAsync(insert, [], CancellationToken.None);
            wire.SuppressReplies();

            var error = await Assert.ThrowsAsync<SqlWorkbench.DatabaseProviders.QueryExecution.Connections.CommitOutcomeUnknownException>(() =>
                session.FinishAsync(commit: true).WaitAsync(TimeSpan.FromSeconds(20)));
            Assert.Contains("Commit outcome could not be confirmed", error.Message, StringComparison.Ordinal);
            Assert.True(session.HasChanges);

            await Assert.ThrowsAsync<InvalidOperationException>(() => session.FinishAsync(commit: true));
            await session.FinishAsync(commit: false);
            Assert.True(session.LastRollbackWasLocal);

            command.CommandText = $"SELECT COUNT(*) FROM {table}";
            Assert.Equal(1, Convert.ToInt32(await command.ExecuteScalarAsync(),
                System.Globalization.CultureInfo.InvariantCulture));
        }
        finally
        {
            command.CommandText = $"DROP TABLE {table}";
            await command.ExecuteNonQueryAsync();
        }
    }

    public static async Task ReadInterruptionReleasesTheSession(
        DatabaseWire wire, IQuerySession interrupted, IQuerySession replacement, string sql)
    {
        var query = new SqlStatement(sql, SqlOperation.Read);
        var initial = await interrupted.ExecuteAsync(query, [], CancellationToken.None);
        using var initialRows = Assert.IsType<DataTable>(initial.Rows);
        Assert.Single(initialRows.Rows.Cast<DataRow>());
        wire.SuppressReplies();

        await Assert.ThrowsAnyAsync<DbException>(() =>
            interrupted.ExecuteAsync(query, [], CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(20)));

        Assert.False(interrupted.HasChanges);
        var recovered = await replacement.ExecuteAsync(query, [], CancellationToken.None);
        using var recoveredRows = Assert.IsType<DataTable>(recovered.Rows);
        Assert.Single(recoveredRows.Rows.Cast<DataRow>());
    }

    public static async Task PagingInterruptionClosesTheResultCursor(DatabaseWire wire, IQuerySession session, string sql)
    {
        var result = await session.ExecuteAsync(new SqlStatement(sql, SqlOperation.Read), [], CancellationToken.None);
        using var firstPage = Assert.IsType<DataTable>(result.Rows);
        using var cursor = Assert.IsType<IQueryCursor>(result.Cursor, exactMatch: false);
        Assert.Equal(QueryResult.PageSize, firstPage.Rows.Count);
        wire.SuppressReplies();

        await Assert.ThrowsAnyAsync<DbException>(async () =>
        {
            while (cursor.IsOpen)
            {
                var page = await cursor.ReadPageAsync(fetchAll: false, CancellationToken.None)
                    .WaitAsync(TimeSpan.FromSeconds(20));
                page.Rows?.Dispose();
            }
        });
        Assert.False(cursor.IsOpen);
        Assert.False(session.HasChanges);
    }
}
