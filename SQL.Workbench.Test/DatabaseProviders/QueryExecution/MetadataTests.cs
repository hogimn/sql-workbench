using System.Collections;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.DatabaseProviders.Oracle.QueryExecution.Metadata;
using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;
using SqlWorkbench.DatabaseProviders.SqlServer.QueryExecution.Metadata;
using Xunit;

namespace SqlWorkbench.DatabaseProvidersTests.QueryExecution;

public sealed class MetadataTests
{
    [Fact]
    public async Task OracleMetadataMapsSchemasObjectsColumnsConstraintsIndexesAndCompletion()
    {
        var responses = new Queue<DataTable>(
        [
            Table([("OWNER", typeof(string))], ["APP"]),
            Table([("NAME", typeof(string)), ("TYPE", typeof(string))], ["ORDERS", "TABLE"]),
            Table([("NAME", typeof(string)), ("TYPE", typeof(string)), ("NULLABLE", typeof(string)),
                ("LENGTH", typeof(int)), ("PRECISION", typeof(int)), ("SCALE", typeof(int)), ("TYPE_OWNER", typeof(string))],
                ["ORDER_ID", "NUMBER", "N", 8, 8, 0, DBNull.Value]),
            Table([("NAME", typeof(string)), ("TYPE", typeof(string)), ("COLUMN", typeof(string)),
                ("POSITION", typeof(int)), ("STATUS", typeof(string)), ("OWNER", typeof(string)), ("REF", typeof(string))],
                ["PK_ORDERS", "Primary key", "ORDER_ID", 1, "ENABLED", DBNull.Value, DBNull.Value]),
            Table([("NAME", typeof(string)), ("TYPE", typeof(string)), ("UNIQUE", typeof(string)),
                ("COLUMN", typeof(string)), ("POSITION", typeof(int)), ("DIRECTION", typeof(string))],
                ["IX_ORDERS", "NORMAL", "UNIQUE", "ORDER_ID", 1, "ASC"]),
            Table([("OWNER", typeof(string)), ("NAME", typeof(string)), ("TYPE", typeof(string))],
                ["APP", "ORDERS", "TABLE"]),
            Table([("NAME", typeof(string)), ("LEFT", typeof(string)), ("RIGHT", typeof(string))],
                ["FK_ORDER_CUSTOMER", "CUSTOMER_ID", "ID"]),
            Table([("NAME", typeof(string)), ("TYPE", typeof(string))], ["ORDER_ID", "NUMBER"])
        ]);
        var metadata = new OracleMetadata(_ => new MetadataConnection(responses.Dequeue()));
        var item = new DatabaseObject("APP", "ORDERS", "TABLE");

        Assert.Equal(["APP"], await metadata.ReadSchemasAsync("test"));
        Assert.Equal(item, Assert.Single(await metadata.ReadObjectsAsync("test", "APP")));
        Assert.Equal("ORDER_ID", Assert.Single(await metadata.ReadColumnsAsync("test", item)).Name);
        Assert.Equal("Primary key", Assert.Single(await metadata.ReadConstraintsAsync("test", item)).Type);
        Assert.Equal("IX_ORDERS", Assert.Single(await metadata.ReadIndexesAsync("test", item)).Name);
        Assert.Equal("ORDERS", Assert.Single(await metadata.FindCompletionObjectsAsync("test", "APP", "ORD")).Name);
        Assert.Equal(("FK_ORDER_CUSTOMER", "CUSTOMER_ID", "ID"),
            Assert.Single(await metadata.FindJoinColumnsAsync("test", item, new DatabaseObject("APP", "CUSTOMER", "TABLE"))));
        Assert.Equal("ORDER_ID", Assert.Single(await metadata.ReadTypeMembersAsync("test", "APP", "ORDER_T")).Name);
        Assert.Empty(responses);
    }

    [Fact]
    public async Task SqlServerMetadataMapsSchemasObjectsColumnsConstraintsIndexesAndCompletion()
    {
        var responses = new Queue<DataTable>(
        [
            Table([("NAME", typeof(string))], ["dbo"]),
            Table([("NAME", typeof(string)), ("TYPE", typeof(string))], ["orders", "TABLE"]),
            Table([("NAME", typeof(string)), ("TYPE", typeof(string))], ["orders", "TABLE"]),
            Table([("NAME", typeof(string)), ("TYPE", typeof(string)), ("NULLABLE", typeof(string)),
                ("LENGTH", typeof(int)), ("PRECISION", typeof(int)), ("SCALE", typeof(int))],
                ["order_id", "int", "NO", 4, 10, 0]),
            Table([("NAME", typeof(string)), ("LEFT", typeof(string)), ("RIGHT", typeof(string))],
                ["FK_order_customer", "customer_id", "id"]),
            Table([("NAME", typeof(string)), ("TYPE", typeof(string)), ("COLUMN", typeof(string)),
                ("POSITION", typeof(int)), ("STATUS", typeof(string)), ("OWNER", typeof(string)), ("REF", typeof(string))],
                ["PK_orders", "Primary key", "order_id", 1, "Enabled", DBNull.Value, DBNull.Value]),
            Table([("NAME", typeof(string)), ("TYPE", typeof(string)), ("UNIQUE", typeof(string)),
                ("COLUMN", typeof(string)), ("POSITION", typeof(int)), ("DIRECTION", typeof(string))],
                ["IX_orders", "CLUSTERED", "Unique", "order_id", 1, "ASC"])
        ]);
        var metadata = new SqlServerMetadata(_ => new MetadataConnection(responses.Dequeue()));
        var item = new DatabaseObject("dbo", "orders", "TABLE");

        Assert.Equal(["dbo"], await metadata.ReadSchemasAsync("test"));
        Assert.Equal(item, Assert.Single(await metadata.ReadObjectsAsync("test", "dbo")));
        Assert.Equal(item, Assert.Single(await metadata.FindCompletionObjectsAsync("test", "dbo", "ord")));
        Assert.Equal("order_id", Assert.Single(await metadata.ReadColumnsAsync("test", item)).Name);
        Assert.Equal(("FK_order_customer", "customer_id", "id"),
            Assert.Single(await metadata.FindJoinColumnsAsync("test", item, new DatabaseObject("dbo", "customer", "TABLE"))));
        Assert.Equal("PK_orders", Assert.Single(await metadata.ReadConstraintsAsync("test", item)).Name);
        Assert.Equal("IX_orders", Assert.Single(await metadata.ReadIndexesAsync("test", item)).Name);
        Assert.Empty(responses);
    }

    private static DataTable Table((string Name, Type Type)[] columns, params object[] values)
    {
        var table = new DataTable();
        foreach (var (name, type) in columns)
        {
            table.Columns.Add(name, type);
        }
        table.Rows.Add(values);
        return table;
    }

    private sealed class MetadataConnection(DataTable response) : DbConnection
    {
        private ConnectionState state = ConnectionState.Closed;

        [AllowNull]
        public override string ConnectionString { get; set; } = "test";
        public override string Database => "test";
        public override string DataSource => "test";
        public override string ServerVersion => "1";
        public override ConnectionState State => state;

        public override void Open() => state = ConnectionState.Open;
        public override void Close() => state = ConnectionState.Closed;
        public override void ChangeDatabase(string databaseName) => throw new NotSupportedException();
        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => throw new NotSupportedException();
        protected override DbCommand CreateDbCommand() => new MetadataCommand(response);
    }

    private sealed class MetadataCommand(DataTable response) : DbCommand
    {
        private readonly MetadataParameters parameters = new();

        [AllowNull]
        public override string CommandText { get; set; } = "";
        public override int CommandTimeout { get; set; }
        public override CommandType CommandType { get; set; }
        public override bool DesignTimeVisible { get; set; }
        public override UpdateRowSource UpdatedRowSource { get; set; }
        protected override DbConnection? DbConnection { get; set; }
        protected override DbParameterCollection DbParameterCollection => parameters;
        protected override DbTransaction? DbTransaction { get; set; }

        public override void Cancel() { }
        public override int ExecuteNonQuery() => throw new NotSupportedException();
        public override object? ExecuteScalar() => throw new NotSupportedException();
        public override void Prepare() { }
        protected override DbParameter CreateDbParameter() => new MetadataParameter();
        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => response.CreateDataReader();
    }

    private sealed class MetadataParameters : DbParameterCollection
    {
        private readonly List<DbParameter> parameters = [];

        public override int Count => parameters.Count;
        public override object SyncRoot => ((ICollection)parameters).SyncRoot;
        public override int Add(object value) { parameters.Add((DbParameter)value); return parameters.Count - 1; }
        public override void AddRange(Array values) { foreach (var value in values) Add(value!); }
        public override void Clear() => parameters.Clear();
        public override bool Contains(object value) => parameters.Contains((DbParameter)value);
        public override bool Contains(string value) => IndexOf(value) >= 0;
        public override void CopyTo(Array array, int index) => ((ICollection)parameters).CopyTo(array, index);
        public override IEnumerator GetEnumerator() => parameters.GetEnumerator();
        public override int IndexOf(object value) => parameters.IndexOf((DbParameter)value);
        public override int IndexOf(string parameterName) => parameters.FindIndex(parameter => parameter.ParameterName == parameterName);
        public override void Insert(int index, object value) => parameters.Insert(index, (DbParameter)value);
        public override void Remove(object value) => parameters.Remove((DbParameter)value);
        public override void RemoveAt(int index) => parameters.RemoveAt(index);
        public override void RemoveAt(string parameterName) => RemoveAt(IndexOf(parameterName));
        protected override DbParameter GetParameter(int index) => parameters[index];
        protected override DbParameter GetParameter(string parameterName) => parameters[IndexOf(parameterName)];
        protected override void SetParameter(int index, DbParameter value) => parameters[index] = value;
        protected override void SetParameter(string parameterName, DbParameter value)
        {
            int index = IndexOf(parameterName);
            if (index < 0) parameters.Add(value); else parameters[index] = value;
        }
    }

    private sealed class MetadataParameter : DbParameter
    {
        public override DbType DbType { get; set; }
        public override ParameterDirection Direction { get; set; }
        public override bool IsNullable { get; set; }
        [AllowNull]
        public override string ParameterName { get; set; } = "";
        [AllowNull]
        public override string SourceColumn { get; set; } = "";
        public override object? Value { get; set; }
        public override bool SourceColumnNullMapping { get; set; }
        public override int Size { get; set; }
        public override void ResetDbType() { }
    }
}
