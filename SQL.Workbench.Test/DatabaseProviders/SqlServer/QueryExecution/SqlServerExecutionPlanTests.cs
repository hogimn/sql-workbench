using SqlWorkbench.DatabaseProviders.SqlServer.QueryExecution.Plans;
using Xunit;

namespace SqlWorkbench.DatabaseProvidersTests.SqlServer.QueryExecution;

public sealed class SqlServerExecutionPlanTests
{
    [Fact]
    public void ParsesEstimatedOperatorsAndActualCounters()
    {
        const string xml = """
            <ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan">
              <BatchSequence><Batch><Statements><StmtSimple><QueryPlan>
                <RelOp NodeId="0" PhysicalOp="Nested Loops" EstimateRows="4" EstimatedTotalSubtreeCost="0.125">
                  <NestedLoops>
                    <RelOp NodeId="1" PhysicalOp="Index Seek" EstimateRows="4">
                      <IndexScan><Object Schema="sales" Table="orders" /></IndexScan>
                    </RelOp>
                  </NestedLoops>
                  <RunTimeInformation><RunTimeCountersPerThread ActualRows="7" /></RunTimeInformation>
                </RelOp>
              </QueryPlan></StmtSimple></Statements></Batch></BatchSequence>
            </ShowPlanXML>
            """;

        var plan = SqlServerExecutionPlans.Parse(xml, isActual: true);

        var root = Assert.Single(plan.Roots);
        Assert.Equal("Nested Loops", root.Operation);
        Assert.Equal(4m, root.Rows);
        Assert.Equal(0.125m, root.Cost);
        Assert.Equal(7m, root.ActualRows);
        Assert.True(root.IsActual);

        var child = Assert.Single(root.Children);
        Assert.Equal("Index Seek", child.Operation);
        Assert.Equal("sales", child.Owner);
        Assert.Equal("orders", child.ObjectName);
        Assert.Equal(0, child.ParentId);
    }

}
