using System.Collections.ObjectModel;
using System.Windows;
using SqlWorkbench.Mvvm;

namespace SqlWorkbench.Favorites;

internal sealed class SqlFavoritesViewModel : ViewModelBase
{
    private readonly string? sourceSql;
    private readonly Profile? sourceConnection;
    private readonly IWorkbenchInteraction interaction;
    private string searchText = "";
    private string favoriteName = "";
    private string feedback = "";
    private SqlFavorite? selectedFavorite;

    public ObservableCollection<SqlFavorite> Favorites { get; }
    public ObservableCollection<SqlFavorite> VisibleFavorites { get; } = [];
    public bool CanSave { get; }
    public string SourceTarget { get; }
    public string SearchText { get => searchText; set { if (Set(ref searchText, value)) RefreshList(); } }
    public string FavoriteName { get => favoriteName; set => Set(ref favoriteName, value); }
    public string Feedback { get => feedback; private set => Set(ref feedback, value); }
    public SqlFavorite? SelectedFavorite
    {
        get => selectedFavorite;
        set
        {
            if (Set(ref selectedFavorite, value))
            {
                Raise(nameof(Preview));
                OpenCommand.NotifyCanExecuteChanged();
                RemoveCommand.NotifyCanExecuteChanged();
            }
        }
    }
    public string Preview => SelectedFavorite?.Sql ?? "";
    public RelayCommand SaveCommand { get; }
    public RelayCommand OpenCommand { get; }
    public RelayCommand RemoveCommand { get; }
    public event Action? OpenRequested;

    public SqlFavoritesViewModel(IReadOnlyList<SqlFavorite> favorites, string? sql, Profile? connection,
        IWorkbenchInteraction interaction)
    {
        Favorites = new ObservableCollection<SqlFavorite>(favorites);
        sourceSql = sql;
        sourceConnection = connection;
        this.interaction = interaction;
        CanSave = !string.IsNullOrWhiteSpace(sql);
        SourceTarget = connection is { } profile ? $"{profile.Name} · {profile.Target}" : "No connection";
        SaveCommand = new RelayCommand(SaveFavorite);
        OpenCommand = new RelayCommand(() =>
        {
            if (SelectedFavorite is { } favorite)
            {
                OpenRequested?.Invoke();
            }
        }, () => SelectedFavorite != null);
        RemoveCommand = new RelayCommand(RemoveFavorite, () => SelectedFavorite != null);
        RefreshList();
    }

    private void SaveFavorite()
    {
        if (!CanSave || string.IsNullOrWhiteSpace(sourceSql))
        {
            return;
        }

        string name = FavoriteName.Trim();
        if (name.Length == 0 || Favorites.Any(item => item.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            Feedback = name.Length == 0 ? "Enter a name for this favorite." : "A favorite with that name already exists.";
            return;
        }

        var favorite = new SqlFavorite(name, sourceSql,
            sourceConnection == null ? null : sourceConnection with { ProtectedPassword = null });
        Favorites.Add(favorite);
        FavoriteName = "";
        SearchText = "";
        RefreshList(favorite);
        Feedback = $"Saved “{favorite.Name}”.";
    }

    private void RemoveFavorite()
    {
        if (SelectedFavorite is not { } favorite || !interaction.Confirm(
                $"Remove “{favorite.Name}” from favorites?", "Remove SQL favorite", MessageBoxButton.OKCancel,
                MessageBoxImage.Question))
        {
            return;
        }

        Favorites.Remove(favorite);
        RefreshList();
        Feedback = $"Removed “{favorite.Name}”.";
    }

    private void RefreshList(SqlFavorite? select = null)
    {
        var visible = Favorites.Where(item => item.Name.Contains(SearchText.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        VisibleFavorites.Clear();
        foreach (var favorite in visible)
        {
            VisibleFavorites.Add(favorite);
        }

        SelectedFavorite = select != null && visible.Contains(select) ? select : visible.FirstOrDefault();
    }
}
