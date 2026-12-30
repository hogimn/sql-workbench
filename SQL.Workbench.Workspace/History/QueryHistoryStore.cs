using System.Text.Json;

namespace SqlWorkbench.Workspace;

public sealed class QueryHistoryStore(string file)
{
    private const int MaxEntries = 100;

    public QueryHistoryEntry[] Read()
    {
        string? snapshot = AtomicFile.ReadText(file);
        if (snapshot == null)
        {
            return [];
        }

        var entries = JsonSerializer.Deserialize<QueryHistoryEntry[]>(snapshot) ?? [];
        return [.. entries.Take(MaxEntries)];
    }

    public void Append(QueryHistoryEntry entry)
    {
        AtomicFile.WithWriterLock("SqlWorkbench.QueryHistory", () =>
        {
            var entries = Read().Prepend(entry).OrderByDescending(item => item.Started).Take(MaxEntries).ToArray();
            AtomicFile.WriteText(file, JsonSerializer.Serialize(entries));
        });
    }
}
