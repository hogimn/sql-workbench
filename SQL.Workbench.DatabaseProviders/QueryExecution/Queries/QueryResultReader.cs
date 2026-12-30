using System.Data;
using System.Data.Common;

namespace SqlWorkbench.DatabaseProviders.QueryExecution.Queries;

internal static class QueryResultReader
{
    public static async Task<QueryResult> ReadPageAsync(DbDataReader reader, DataTable schema, IQueryCursor cursor,
        int pageSize, CancellationToken cancellationToken, Action? cancel = null, Action? prepare = null)
    {
        if (!cursor.IsOpen)
        {
            throw new InvalidOperationException("This result cursor is closed. Run the query again.");
        }

        prepare?.Invoke();
        var page = schema.Clone();
        try
        {
            await ReadRowsAsync(reader, page, pageSize, cancellationToken);
            bool pageIsFull = page.Rows.Count == pageSize;
            if (!pageIsFull)
            {
                cursor.Dispose();
            }
            return new QueryResult(page, pageIsFull, null, pageIsFull ? cursor : null);
        }
        catch
        {
            page.Dispose();
            try
            {
                cancel?.Invoke();
            }
            finally
            {
                cursor.Dispose();
            }
            throw;
        }
    }

    public static async Task<List<T>> ReadAllAsync<T>(DbDataReader reader, Func<DbDataReader, T> readRow,
        CancellationToken cancellationToken = default)
    {
        var rows = new List<T>();
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(readRow(reader));
        }
        return rows;
    }

    public static DataTable CreateTable(DbDataReader reader)
    {
        var table = new DataTable();
        for (int index = 0; index < reader.FieldCount; index++)
        {
            string label = reader.GetName(index);
            string name = string.IsNullOrEmpty(label) ? $"Column {index + 1}" : label;
            for (int suffix = 2; table.Columns.Contains(name); suffix++)
            {
                name = $"{label} ({suffix})";
            }
            table.Columns.Add(name, typeof(object));
        }
        return table;
    }

    public static async Task ReadRowsAsync(DbDataReader reader, DataTable table, int maxRows,
        CancellationToken cancellationToken)
    {
        while (table.Rows.Count < maxRows && await reader.ReadAsync(cancellationToken))
        {
            var values = new object[reader.FieldCount];
            reader.GetValues(values);
            table.Rows.Add(values);
        }
    }

    public static async Task<bool> ReadRowsForPlanAsync(DbDataReader reader, DataTable table, int maxRows,
        CancellationToken cancellationToken)
    {
        await ReadRowsAsync(reader, table, maxRows, cancellationToken);
        if (table.Rows.Count < maxRows || !await reader.ReadAsync(cancellationToken))
        {
            return false;
        }

        // Finish reading so that the plan describes execution of the entire query.
        while (await reader.ReadAsync(cancellationToken))
        {
        }
        return true;
    }
}
