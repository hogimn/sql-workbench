using SqlWorkbench.DatabaseProviders.Oracle.QueryExecution.Plans;
using Xunit;

namespace SqlWorkbench.DatabaseProvidersTests.Oracle.QueryExecution;

public sealed class OraclePlanStatisticsTests
{
    [Fact]
    public void StatisticsHintMergesWithExistingTopLevelHintAfterCte()
    {
        const string sql = "WITH c AS (SELECT 1 id FROM dual) SELECT /*+ FIRST_ROWS(1) */ id FROM c";
        string instrumented = OraclePlanStatistics.AddHint(sql, "/* plan test */");
        Assert.Equal("/* plan test */ WITH c AS (SELECT 1 id FROM dual) SELECT /*+ GATHER_PLAN_STATISTICS  FIRST_ROWS(1) */ id FROM c",
            instrumented);
    }

    [Fact]
    public void StatisticsRejectsStatementsWithoutTopLevelSelect() =>
        Assert.Throws<InvalidOperationException>(() =>
            OraclePlanStatistics.AddHint("UPDATE jobs SET status = 'done'", "/* test */"));
}
