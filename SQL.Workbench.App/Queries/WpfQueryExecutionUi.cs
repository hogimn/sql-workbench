using System.Windows;
using SqlWorkbench.DatabaseProviders.QueryExecution.Plans;

namespace SqlWorkbench.Queries;

internal sealed class WpfQueryExecutionUi(Window owner) : IQueryExecutionUi
{
    public IReadOnlyDictionary<string, QueryParameter>? PromptForBindValues(IReadOnlyList<string> names, string target)
    {
        var dialog = new BindParametersWindow(names, target) { Owner = owner };
        return dialog.ShowDialog() == true
            ? dialog.Values.ToDictionary(bind => bind.Name, StringComparer.OrdinalIgnoreCase)
            : null;
    }

    public void ShowExecutionPlan(string tabName, string target, ExecutionPlan plan)
    {
        var window = new ExecutionPlanWindow(tabName, target, plan) { Owner = owner };
        window.Show();
        window.FocusPlanTree();
    }
}
