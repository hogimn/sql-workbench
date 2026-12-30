using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using SqlWorkbench.DatabaseProviders.QueryExecution.Connections;
using Xunit;

namespace SqlWorkbench.DatabaseProvidersTests.QueryExecution;

public sealed class DatabaseConnectionTests
{
    [Fact]
    public async Task OpensAClosedConnection()
    {
        using var connection = new TestConnection();

        await QuerySessionConnection.OpenAsync(connection, hasPendingChanges: false, CancellationToken.None);

        Assert.Equal(ConnectionState.Open, connection.State);
        Assert.Equal(1, connection.OpenCount);
    }

    [Fact]
    public async Task ReusesAnOpenConnection()
    {
        using var connection = new TestConnection();
        connection.Open();

        await QuerySessionConnection.OpenAsync(connection, hasPendingChanges: true, CancellationToken.None);

        Assert.Equal(1, connection.OpenCount);
    }

    [Fact]
    public async Task DoesNotReconnectWithPendingChanges()
    {
        using var connection = new TestConnection();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            QuerySessionConnection.OpenAsync(connection, hasPendingChanges: true, CancellationToken.None));

        Assert.Contains("Choose Rollback", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, connection.OpenCount);
    }

    [Fact]
    public async Task OpensBrokenConnectionAgainWithoutPendingChanges()
    {
        using var connection = new TestConnection();
        connection.Break();

        await QuerySessionConnection.OpenAsync(connection, hasPendingChanges: false, CancellationToken.None);

        Assert.Equal(ConnectionState.Open, connection.State);
        Assert.Equal(1, connection.CloseCount);
        Assert.Equal(1, connection.OpenCount);
    }

    [Fact]
    public async Task ConnectionTestOpensAndDisposesConnection()
    {
        var connection = new TestConnection();

        await DatabaseConnectionTester.TestAsync(connection);

        Assert.Equal(1, connection.OpenCount);
        Assert.True(connection.IsDisposed);
    }

    [Fact]
    public void LostTransactionRejectsCommitAndAllowsLocalRollback()
    {
        using var connection = new TestConnection();

        Assert.Throws<InvalidOperationException>(() => QuerySessionConnection.CanFinishOnServer(connection, commit: true));
        Assert.False(QuerySessionConnection.CanFinishOnServer(connection, commit: false));
        Assert.Equal(0, connection.OpenCount);
    }

    [Fact]
    public async Task FailedCommitClosesConnectionAndMarksTheOutcomeUnknown()
    {
        using var connection = new TestConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction();

        var error = await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
            QuerySessionConnection.CommitAsync(connection, transaction));

        Assert.IsType<InvalidOperationException>(error.InnerException);
        Assert.Equal(ConnectionState.Closed, connection.State);
    }

    [Fact]
    public async Task FailedCloseKeepsBothCommitAndCloseErrors()
    {
        using var connection = new TestConnection { CloseError = new InvalidOperationException("Close failed.") };
        connection.Open();
        using var transaction = connection.BeginTransaction();

        var error = await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
            QuerySessionConnection.CommitAsync(connection, transaction));

        var failures = Assert.IsType<AggregateException>(error.InnerException).InnerExceptions;
        Assert.IsType<InvalidOperationException>(failures[0]);
        Assert.IsType<InvalidOperationException>(failures[1]);
    }

    private sealed class TestConnection : DbConnection
    {
        private ConnectionState state = ConnectionState.Closed;

        public int OpenCount { get; private set; }
        public int CloseCount { get; private set; }
        public bool IsDisposed { get; private set; }
        public Exception? CloseError { get; init; }
        [AllowNull]
        public override string ConnectionString { get; set; } = "test";
        public override string Database => "test";
        public override string DataSource => "test";
        public override string ServerVersion => "1";
        public override ConnectionState State => state;

        public override void Open()
        {
            OpenCount++;
            state = ConnectionState.Open;
        }

        public override void Close()
        {
            CloseCount++;
            state = ConnectionState.Closed;
        }

        public override Task CloseAsync()
        {
            if (CloseError != null)
            {
                throw CloseError;
            }
            Close();
            return Task.CompletedTask;
        }

        public void Break() => state = ConnectionState.Broken;
        public override void ChangeDatabase(string databaseName) => throw new NotSupportedException();
        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => new TestTransaction(this);
        protected override DbCommand CreateDbCommand() => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class TestTransaction(DbConnection connection) : DbTransaction
    {
        public override IsolationLevel IsolationLevel => IsolationLevel.ReadCommitted;
        protected override DbConnection DbConnection => connection;
        public override void Commit() => throw new InvalidOperationException("Commit failed.");
        public override void Rollback() => throw new NotSupportedException();
    }
}
