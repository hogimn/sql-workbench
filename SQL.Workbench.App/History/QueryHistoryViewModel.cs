using System.Collections.ObjectModel;
using SqlWorkbench.Mvvm;

namespace SqlWorkbench.History;

internal sealed class QueryHistoryViewModel : ViewModelBase
{
    private static readonly string[] AllConnections = ["All connections"];
    private readonly IReadOnlyList<QueryHistoryEntry> history;
    private string searchText = "";
    private string? selectedConnection;
    private DateTime? selectedDate;
    private QueryHistoryEntry? selectedEntry;
    private string status = "";
    private bool isCalendarOpen;

    public ObservableCollection<string> Connections { get; }
    public ObservableCollection<QueryHistoryEntry> Entries { get; } = [];
    public string SearchText { get => searchText; set { if (Set(ref searchText, value)) ApplyFilter(); } }
    public string? SelectedConnection { get => selectedConnection; set { if (Set(ref selectedConnection, value)) ApplyFilter(); } }
    public DateTime? SelectedDate
    {
        get => selectedDate;
        set
        {
            if (Set(ref selectedDate, value))
            {
                Raise(nameof(DateLabel));
                Raise(nameof(CalendarDisplayDate));
                ApplyFilter();
                if (value != null)
                {
                    IsCalendarOpen = false;
                }
            }
        }
    }
    public QueryHistoryEntry? SelectedEntry
    {
        get => selectedEntry;
        set
        {
            if (Set(ref selectedEntry, value))
            {
                Raise(nameof(SqlPreview));
                Raise(nameof(SelectedTarget));
                OpenCommand.NotifyCanExecuteChanged();
                SaveAsFavoriteCommand.NotifyCanExecuteChanged();
            }
        }
    }
    public string Status { get => status; private set => Set(ref status, value); }
    public bool IsCalendarOpen { get => isCalendarOpen; set => Set(ref isCalendarOpen, value); }
    public DateTime CalendarDisplayDate => SelectedDate ?? DateTime.Today;
    public string SqlPreview => SelectedEntry?.Sql ?? "";
    public string SelectedTarget => SelectedEntry == null ? "" : $"Recorded connection: {SelectedEntry.Target}";
    public string DateLabel => SelectedDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? "Any date";
    public RelayCommand ClearDateCommand { get; }
    public RelayCommand ShowCalendarCommand { get; }
    public RelayCommand CloseCalendarCommand { get; }
    public RelayCommand OpenCommand { get; }
    public RelayCommand SaveAsFavoriteCommand { get; }
    public event Action<QueryHistoryEntry, bool>? OpenRequested;

    public QueryHistoryViewModel(IReadOnlyList<QueryHistoryEntry> history)
    {
        this.history = history;
        Connections = new ObservableCollection<string>(AllConnections.Concat(history.Select(entry => entry.Target)
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)));
        selectedConnection = Connections[0];
        ClearDateCommand = new RelayCommand(() => { SelectedDate = null; IsCalendarOpen = false; });
        ShowCalendarCommand = new RelayCommand(() => IsCalendarOpen = true);
        CloseCalendarCommand = new RelayCommand(() => IsCalendarOpen = false);
        OpenCommand = new RelayCommand(() => OpenSelected(false), () => SelectedEntry != null);
        SaveAsFavoriteCommand = new RelayCommand(() => OpenSelected(true), () => SelectedEntry != null);
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        string? target = SelectedConnection == Connections[0] ? null : SelectedConnection;
        var visibleEntries = history
            .Where(entry => target == null || entry.Target.Equals(target, StringComparison.OrdinalIgnoreCase))
            .Where(entry => SelectedDate == null || entry.Started.Date == SelectedDate.Value.Date)
            .Where(entry => MatchesSearch(entry, SearchText.Trim()))
            .ToArray();

        Entries.Clear();
        foreach (var entry in visibleEntries)
        {
            Entries.Add(entry);
        }

        Status = $"{visibleEntries.Length:N0} of {history.Count:N0} saved runs";
        SelectedEntry = visibleEntries.FirstOrDefault();
    }

    private static bool MatchesSearch(QueryHistoryEntry entry, string search) =>
        entry.Sql.Contains(search, StringComparison.OrdinalIgnoreCase) ||
        entry.Target.Contains(search, StringComparison.OrdinalIgnoreCase) ||
        entry.Outcome.Contains(search, StringComparison.OrdinalIgnoreCase);

    private void OpenSelected(bool saveAsFavorite)
    {
        if (SelectedEntry is { } entry)
        {
            OpenRequested?.Invoke(entry, saveAsFavorite);
        }
    }
}
