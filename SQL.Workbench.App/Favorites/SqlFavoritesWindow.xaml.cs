using SqlWorkbench.Favorites;

namespace SqlWorkbench;

public partial class SqlFavoritesWindow : Wpf.Ui.Controls.FluentWindow
{
    private readonly SqlFavoritesViewModel viewModel;
    internal List<SqlFavorite> Favorites => [.. viewModel.Favorites];
    internal SqlFavorite? SelectedFavorite => viewModel.SelectedFavorite;

    internal SqlFavoritesWindow(IReadOnlyList<SqlFavorite> favorites, string? sql, Profile? connection)
    {
        InitializeComponent();
        viewModel = new SqlFavoritesViewModel(favorites, sql, connection, new WpfWorkbenchInteraction(this));
        DataContext = viewModel;
        viewModel.OpenRequested += () => DialogResult = true;
    }
}
