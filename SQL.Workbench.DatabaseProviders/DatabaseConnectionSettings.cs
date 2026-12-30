namespace SqlWorkbench.DatabaseProviders;

public sealed record DatabaseConnectionSettings(string Host, string Port, string Database, string Username,
    string? ConnectionAlias = null, string? AliasDirectory = null, bool TrustServerCertificate = false,
    IReadOnlyDictionary<string, string>? Options = null);
