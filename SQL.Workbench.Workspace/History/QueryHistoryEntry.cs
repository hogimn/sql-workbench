using System.Text.Json.Serialization;

namespace SqlWorkbench.Workspace;

public sealed record QueryHistoryEntry(DateTime Started, Profile Connection, string Sql, string Outcome, TimeSpan Elapsed)
{
    [JsonIgnore]
    public string Target => $"{Connection.Name} · {Connection.Target}";

    [JsonIgnore]
    public string Preview
    {
        get
        {
            string firstLine = Sql.Split('\n', 2)[0].TrimEnd();
            return firstLine.Length > 140 ? firstLine[..140] + "…" : firstLine;
        }
    }
}
