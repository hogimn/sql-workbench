using System.IO;
using System.Text.Json;
using System.Windows;

namespace SqlWorkbench;

public partial class MainWindow
{
    private void OpenHistory()
    {
        QueryHistoryEntry[] entries;
        try
        {
            entries = queryHistory.Read();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            viewModel.Status = $"Could not read query history. {error.Message}";
            return;
        }
        var history = new QueryHistoryWindow(entries) { Owner = this };
        if (history.ShowDialog() == true && history.SelectedEntry is { } entry)
        {
            if (history.SaveSelectedAsFavorite)
            {
                ShowFavorites(entry.Sql, entry.Connection);
            }
            else
            {
                AddTab(entry.Sql, entry.Connection).Sql.Focus();
            }
        }
    }
}
