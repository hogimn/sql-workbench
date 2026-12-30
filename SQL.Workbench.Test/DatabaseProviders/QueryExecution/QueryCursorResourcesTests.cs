using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;
using Xunit;

namespace SqlWorkbench.DatabaseProvidersTests.QueryExecution;

public sealed class QueryCursorResourcesTests
{
    [Fact]
    public void DisposeClosesReaderReleasesCursorAndDisposesCommandOnlyOnce()
    {
        using var source = new DataTable();
        source.Columns.Add("ID", typeof(int));
        using var reader = source.CreateDataReader();
        var command = new TestCommand();
        int releaseCount = 0;
        var resources = new QueryCursorResources(command, reader, () => releaseCount++);

        Assert.True(resources.IsOpen);
        Assert.Equal("ID", resources.Schema.Columns[0].ColumnName);

        resources.Dispose();
        resources.Dispose();

        Assert.False(resources.IsOpen);
        Assert.True(reader.IsClosed);
        Assert.Equal(1, releaseCount);
        Assert.True(command.IsDisposed);
    }

    private sealed class TestCommand : DbCommand
    {
        public bool IsDisposed { get; private set; }

        [AllowNull]
        public override string CommandText { get; set; } = "";
        public override int CommandTimeout { get; set; }
        public override CommandType CommandType { get; set; }
        public override bool DesignTimeVisible { get; set; }
        public override UpdateRowSource UpdatedRowSource { get; set; }
        protected override DbConnection? DbConnection { get; set; }
        protected override DbParameterCollection DbParameterCollection => throw new NotSupportedException();
        protected override DbTransaction? DbTransaction { get; set; }

        public override void Cancel() { }
        public override int ExecuteNonQuery() => throw new NotSupportedException();
        public override object? ExecuteScalar() => throw new NotSupportedException();
        public override void Prepare() { }
        protected override DbParameter CreateDbParameter() => throw new NotSupportedException();
        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }
}
