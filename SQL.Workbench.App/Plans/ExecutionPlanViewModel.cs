using SqlWorkbench.DatabaseProviders.QueryExecution.Plans;
using SqlWorkbench.Mvvm;

namespace SqlWorkbench.Plans;

internal sealed class ExecutionPlanViewModel : ViewModelBase
{
    private ExecutionPlanStep? selectedStep;
    private string feedback = "";

    public string Heading { get; }
    public string WindowTitle { get; }
    public string Target { get; }
    public string PlanText { get; }
    public string ScopeLabel { get; }
    public IReadOnlyList<ExecutionPlanStep> Roots { get; }
    public ExecutionPlanStep? SelectedStep { get => selectedStep; set => Set(ref selectedStep, value); }
    public string Feedback { get => feedback; private set => Set(ref feedback, value); }
    public RelayCommand CopyPlanCommand { get; }
    public RelayCommand CloseCommand { get; }
    public event Action? CloseRequested;

    public ExecutionPlanViewModel(string tabName, string target, ExecutionPlan plan,
        IWorkbenchInteraction interaction)
    {
        Heading = plan.IsActual ? "Actual execution plan" : "Estimated execution plan";
        WindowTitle = $"{Heading} · {tabName}";
        Target = target;
        PlanText = plan.Text;
        ScopeLabel = plan.IsActual ? "All result rows fetched." : "";
        Roots = plan.Roots;
        SelectedStep = Roots.Count > 0 ? Roots[0] : null;
        CopyPlanCommand = new RelayCommand(() =>
        {
            try
            {
                interaction.CopyText(PlanText);
                Feedback = "Plan text copied.";
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                Feedback = "Could not access the clipboard. Try again.";
            }
        });
        CloseCommand = new RelayCommand(() => CloseRequested?.Invoke());
    }
}
