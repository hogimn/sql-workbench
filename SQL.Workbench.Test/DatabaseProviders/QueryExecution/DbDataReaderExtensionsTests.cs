using System.Data;
using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;
using Xunit;

namespace SqlWorkbench.DatabaseProvidersTests.QueryExecution;

public sealed class DbDataReaderExtensionsTests
{
    [Fact]
    public void ReadsNullableValuesFromDatabaseRows()
    {
        using var table = new DataTable();
        table.Columns.Add("count", typeof(int));
        table.Columns.Add("price", typeof(decimal));
        table.Columns.Add("name", typeof(string));
        table.Rows.Add(4, 2.5m, "Sample");
        table.Rows.Add(DBNull.Value, DBNull.Value, DBNull.Value);
        using var reader = table.CreateDataReader();

        Assert.True(reader.Read());
        Assert.Equal(4, reader.GetInt32OrNull(0));
        Assert.Equal(2.5m, reader.GetDecimalOrNull(1));
        Assert.Equal("Sample", reader.GetStringOrNull(2));

        Assert.True(reader.Read());
        Assert.Null(reader.GetInt32OrNull(0));
        Assert.Null(reader.GetDecimalOrNull(1));
        Assert.Null(reader.GetStringOrNull(2));
    }
}
