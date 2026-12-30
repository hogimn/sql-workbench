using Xunit;

namespace SqlWorkbench.AppTests;

internal sealed class WindowsSqlServerFactAttribute : FactAttribute
{
    public WindowsSqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SQL_WORKBENCH_SQLSERVER_CONNECTION")))
        {
            Skip = "Set SQL_WORKBENCH_SQLSERVER_CONNECTION to run the Windows SQL Server integration test.";
        }
    }
}
