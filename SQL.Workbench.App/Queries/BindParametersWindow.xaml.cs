using System.Windows;
using SqlWorkbench.Queries;

namespace SqlWorkbench;

public partial class BindParametersWindow : Wpf.Ui.Controls.FluentWindow
{
    private readonly BindParametersViewModel viewModel;
    internal IReadOnlyList<QueryParameter> Values => viewModel.Values;

    internal BindParametersWindow(IReadOnlyList<string> names, string target)
    {
        viewModel = new BindParametersViewModel(names, target);
        DataContext = viewModel;
        InitializeComponent();
        viewModel.CloseRequested += accepted => DialogResult = accepted;
    }
}
