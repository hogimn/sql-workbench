using System.Windows;
using SqlWorkbench.Explorer;
using SqlWorkbench.DatabaseProviders.Contracts;

namespace SqlWorkbench;

public partial class ObjectDetailsWindow : Wpf.Ui.Controls.FluentWindow
{
    private readonly ObjectDetailsViewModel viewModel;

    internal ObjectDetailsWindow(TabConnection connection, DatabaseObject item)
    {
        InitializeComponent();
        viewModel = new ObjectDetailsViewModel(connection, item, new WpfWorkbenchInteraction(this));
        DataContext = viewModel;
        viewModel.OpenSelectRequested += () => DialogResult = true;
        viewModel.LoadSelectedTabCommand.Execute(null);
    }
}
