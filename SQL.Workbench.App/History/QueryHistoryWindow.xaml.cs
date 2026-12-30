using SqlWorkbench.History;

namespace SqlWorkbench;

public partial class QueryHistoryWindow : Wpf.Ui.Controls.FluentWindow
{
    private readonly QueryHistoryViewModel viewModel;
    internal QueryHistoryEntry? SelectedEntry => viewModel.SelectedEntry;
    internal bool SaveSelectedAsFavorite { get; private set; }

    internal QueryHistoryWindow(IReadOnlyList<QueryHistoryEntry> history)
    {
        InitializeComponent();
        viewModel = new QueryHistoryViewModel(history);
        DataContext = viewModel;
        viewModel.OpenRequested += (entry, saveAsFavorite) =>
        {
            SaveSelectedAsFavorite = saveAsFavorite;
            DialogResult = true;
        };
    }
}
