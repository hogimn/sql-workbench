using System.Text.Json.Serialization;

namespace SqlWorkbench.Workspace;

public sealed record Profile(string Name, string Host, string Port, string Service, string Username,
    string? ProtectedPassword = null, int IdleDisconnectMinutes = Profile.DefaultIdleDisconnectMinutes,
    [property: JsonPropertyName("TnsAlias")] string? ConnectionAlias = null,
    [property: JsonPropertyName("TnsDirectory")] string? AliasDirectory = null,
    [property: JsonConverter(typeof(DatabaseProviderJsonConverter))] string Provider = Profile.DefaultProviderName,
    bool TrustServerCertificate = false, IReadOnlyDictionary<string, string>? ConnectionOptions = null)
{
    public const string DefaultProviderName = "Oracle";
    public const int DefaultIdleDisconnectMinutes = 30;

    public string Target => ConnectionAlias is { } alias
        ? $"Alias · {alias} · {Username}"
        : $"{Host}:{Port}/{Service} · {Username}";

    public bool HasSameCredentialsTarget(Profile other)
    {
        if (Provider != other.Provider || Username != other.Username || ConnectionAlias != other.ConnectionAlias ||
            !SameConnectionOptions(other))
        {
            return false;
        }

        return ConnectionAlias == null
            ? Host == other.Host && Port == other.Port && Service == other.Service
            : AliasDirectory == other.AliasDirectory;
    }

    public bool HasSameNameAndCredentialsTarget(Profile other) =>
        Name == other.Name && HasSameCredentialsTarget(other);

    private bool SameConnectionOptions(Profile other)
    {
        if ((ConnectionOptions?.Count ?? 0) != (other.ConnectionOptions?.Count ?? 0))
        {
            return false;
        }
        return ConnectionOptions == null || ConnectionOptions.All(option =>
            other.ConnectionOptions?.TryGetValue(option.Key, out string? value) == true && value == option.Value);
    }
}
