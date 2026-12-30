using System.Windows;
using SqlWorkbench.DatabaseProviders.QueryExecution.Plans;
using SqlWorkbench.Plans;

namespace SqlWorkbench;

public partial class ExecutionPlanWindow : Wpf.Ui.Controls.FluentWindow
{
    private readonly ExecutionPlanViewModel viewModel;

    internal ExecutionPlanWindow(string tabName, string target, ExecutionPlan plan)
    {
        InitializeComponent();
        viewModel = new ExecutionPlanViewModel(tabName, target, plan, new WpfWorkbenchInteraction(this));
        DataContext = viewModel;
        viewModel.CloseRequested += Close;
    }

    private void StepSelectionChanged(object sender, RoutedPropertyChangedEventArgs<object> e) =>
        viewModel.SelectedStep = e.NewValue as ExecutionPlanStep;
}
