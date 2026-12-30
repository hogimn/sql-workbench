using SqlWorkbench.DatabaseProviders.Oracle.QueryExecution.Plans;
using SqlWorkbench.DatabaseProviders.QueryExecution.Plans;
using Xunit;

namespace SqlWorkbench.DatabaseProvidersTests.Oracle.QueryExecution;

public sealed class OracleExecutionPlanTests
{
    [Fact]
    public void ConnectsChildrenToEarlierParentsAndKeepsOrphansAsRoots()
    {
        var scan = new ExecutionPlanStep(3, 2, "TABLE ACCESS", "FULL", "SALES", "ORDERS", 4, 2, null, null);
        var join = new ExecutionPlanStep(2, 0, "NESTED LOOPS", null, null, null, 4, 3, null, null);
        var root = new ExecutionPlanStep(0, null, "SELECT STATEMENT", null, null, null, 4, 4, null, null);
        var orphan = new ExecutionPlanStep(4, 99, "FILTER", null, null, null, 1, 1, null, null);

        var roots = OracleExecutionPlans.BuildTree([scan, join, root, orphan]);

        Assert.Equal([root, orphan], roots);
        Assert.Same(join, Assert.Single(root.Children));
        Assert.Same(scan, Assert.Single(join.Children));
        Assert.Empty(orphan.Children);
    }
}
