using SqlWorkbench.DatabaseProviders.QueryExecution.Plans;
using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;

namespace SqlWorkbench.Queries;

internal interface IQueryExecutionUi
{
    IReadOnlyDictionary<string, QueryParameter>? PromptForBindValues(IReadOnlyList<string> names, string target);
    void ShowExecutionPlan(string tabName, string target, ExecutionPlan plan);
}
