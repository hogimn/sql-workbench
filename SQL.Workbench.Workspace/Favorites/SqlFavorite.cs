using System.Text.Json.Serialization;

namespace SqlWorkbench.Workspace;

public sealed record SqlFavorite(string Name, string Sql, Profile? Connection)
{
    [JsonIgnore]
    public string Target => Connection is { } profile ? $"{profile.Name} · {profile.Target}" : "No connection";
}
