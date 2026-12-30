using System.Windows;

namespace SqlWorkbench;

public partial class MainWindow
{
    private void OpenFavorites()
    {
        var editor = ActiveEditor;
        string? sql = editor?.Sql is { SelectionLength: > 0 } input ? input.SelectedText : editor?.Sql.Text;
        ShowFavorites(sql, editor?.Database.Profile);
    }

    private void ShowFavorites(string? sql, Profile? connection)
    {
        var dialog = new SqlFavoritesWindow(WorkspaceSession.Favorites, sql, connection) { Owner = this };
        bool open = dialog.ShowDialog() == true;
        bool changed = !WorkspaceSession.Favorites.SequenceEqual(dialog.Favorites);
        WorkspaceSession.ReplaceFavorites(dialog.Favorites);
        if (open && dialog.SelectedFavorite is { } favorite)
        {
            AddTab(favorite.Sql, favorite.Connection, inheritConnection: false).Sql.Focus();
        }
        if (changed || open)
        {
            SaveWorkspace();
        }
    }
}
