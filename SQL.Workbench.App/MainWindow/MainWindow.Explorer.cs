using System.Windows;
using SqlWorkbench.DatabaseProviders.Contracts;

namespace SqlWorkbench;

public partial class MainWindow
{
    private Task RefreshExplorerAsync() => viewModel.Explorer.RefreshAsync(ActiveEditor?.Database);

    private void PreviewExplorerObject(TabConnection connection, DatabaseObject item)
    {
        var editor = AddTab(connection.SelectAll(item));
        _ = queryRunCommands.RunAsync(editor, SqlRunMode.Statement);
    }

    private void ShowObjectDetails(TabConnection connection, DatabaseObject item)
    {
        var details = new ObjectDetailsWindow(connection, item) { Owner = this };
        if (details.ShowDialog() == true)
        {
            AddTab(connection.SelectAll(item)).Sql.Focus();
        }
    }
}
