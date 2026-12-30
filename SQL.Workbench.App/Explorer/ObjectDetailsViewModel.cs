using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using SqlWorkbench.DatabaseProviders.Contracts;

namespace SqlWorkbench.Explorer;

internal sealed class ObjectDetailsViewModel : ViewModelBase
{
    private readonly TabConnection connection;
    private readonly DatabaseObject item;
    private readonly HashSet<string> loadedTabs = new(StringComparer.Ordinal);
    private string feedback = "";
    private string selectedTab = "Columns";
    private bool isLoading;

    public string Heading { get; }
    public string QualifiedName { get; }
    public bool ShowIndexes => connection.Database.Metadata.SupportsIndexes && item.Type == "TABLE";
    public bool ShowConstraints => connection.Database.Metadata.SupportsConstraints;
    public ObservableCollection<ColumnInfo> Columns { get; } = [];
    public ObservableCollection<ConstraintInfo> Constraints { get; } = [];
    public ObservableCollection<IndexInfo> Indexes { get; } = [];
    public string Feedback { get => feedback; private set => Set(ref feedback, value); }
    public bool IsLoading { get => isLoading; private set => Set(ref isLoading, value); }
    public string SelectedTab
    {
        get => selectedTab;
        set
        {
            if (Set(ref selectedTab, value))
            {
                _ = LoadSelectedTabAsync();
            }
        }
    }
    public RelayCommand LoadSelectedTabCommand { get; }
    public RelayCommand CopyNameCommand { get; }
    public RelayCommand OpenSelectCommand { get; }
    public event Action? OpenSelectRequested;

    public ObjectDetailsViewModel(TabConnection connection, DatabaseObject item, IWorkbenchInteraction interaction)
    {
        this.connection = connection;
        this.item = item;
        QualifiedName = connection.FormatQualifiedName(item);
        Heading = $"{QualifiedName} · {item.Type.ToLowerInvariant()}";
        LoadSelectedTabCommand = new RelayCommand(() => _ = LoadSelectedTabAsync());
        CopyNameCommand = new RelayCommand(() =>
        {
            try
            {
                interaction.CopyText(QualifiedName);
                Feedback = "Qualified name copied.";
            }
            catch (ExternalException)
            {
                Feedback = "Could not access the clipboard. Try again.";
            }
        });
        OpenSelectCommand = new RelayCommand(() => OpenSelectRequested?.Invoke());
    }

    private async Task LoadSelectedTabAsync()
    {
        string tab = SelectedTab;
        if (loadedTabs.Contains(tab))
        {
            return;
        }

        IsLoading = true;
        Feedback = "Loading object metadata…";
        try
        {
            int count = tab switch
            {
                "Columns" => await LoadColumnsAsync(),
                "Constraints" when ShowConstraints => await LoadConstraintsAsync(),
                "Indexes" when ShowIndexes => await LoadIndexesAsync(),
                _ => 0
            };
            loadedTabs.Add(tab);
            if (SelectedTab == tab)
            {
                Feedback = count == 0 ? "No visible metadata for this object." : $"{count:N0} rows";
            }
        }
        catch (Exception error)
        {
            if (SelectedTab == tab)
            {
                Feedback = error.Message;
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task<int> LoadColumnsAsync()
    {
        var columns = await connection.ReadColumnsAsync(item);
        Replace(Columns, columns);
        return columns.Count;
    }

    private async Task<int> LoadConstraintsAsync()
    {
        var constraints = await connection.Database.Metadata.ReadConstraintsAsync(connection.ConnectionString, item);
        Replace(Constraints, constraints);
        return constraints.Count;
    }

    private async Task<int> LoadIndexesAsync()
    {
        var indexes = await connection.Database.Metadata.ReadIndexesAsync(connection.ConnectionString, item);
        Replace(Indexes, indexes);
        return indexes.Count;
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> values)
    {
        target.Clear();
        foreach (var value in values)
        {
            target.Add(value);
        }
    }
}
