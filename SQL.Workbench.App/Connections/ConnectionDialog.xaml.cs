using System.ComponentModel;
using SqlWorkbench.Connections;
using System.Windows.Controls;

namespace SqlWorkbench;

public partial class ConnectionDialog : Wpf.Ui.Controls.FluentWindow
{
    private readonly ConnectionDialogViewModel viewModel;
    internal Profile? Profile => viewModel.ConnectedProfile;
    internal string? ConnectionString => viewModel.ConnectionString;
    internal IReadOnlyList<Profile> Profiles => viewModel.GetProfiles();
    internal string? DefaultAliasDirectory => viewModel.DefaultAliasDirectory;

    internal ConnectionDialog(IReadOnlyList<Profile> saved, Profile? preferred, string? defaultAliasDirectory)
    {
        InitializeComponent();
        viewModel = new ConnectionDialogViewModel(saved, preferred, defaultAliasDirectory,
            new WpfWorkbenchInteraction(this));
        DataContext = viewModel;
        viewModel.CloseRequested += accepted => DialogResult = accepted;
        Closing += (_, args) => args.Cancel = viewModel.IsBusy;
    }
}
