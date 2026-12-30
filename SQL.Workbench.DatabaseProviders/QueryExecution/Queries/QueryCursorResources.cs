using System.Data;
using System.Data.Common;

namespace SqlWorkbench.DatabaseProviders.QueryExecution.Queries;

internal sealed class QueryCursorResources(DbCommand command, DbDataReader reader, Action released) : IDisposable
{
    public DataTable Schema { get; } = QueryResultReader.CreateTable(reader);
    public bool IsOpen { get; private set; } = true;

    public void Dispose()
    {
        if (!IsOpen)
        {
            return;
        }

        IsOpen = false;
        try
        {
            reader.Dispose();
        }
        finally
        {
            try
            {
                released();
            }
            finally
            {
                try
                {
                    command.Dispose();
                }
                finally
                {
                    Schema.Dispose();
                }
            }
        }
    }
}
