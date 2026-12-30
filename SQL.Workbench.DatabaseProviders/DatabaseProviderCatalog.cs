namespace SqlWorkbench.DatabaseProviders;

public static class DatabaseProviderCatalog
{
    private static readonly Dictionary<string, IDatabaseProvider> Providers = typeof(DatabaseProviderCatalog).Assembly
        .GetTypes()
        .Where(type => type is { IsClass: true, IsAbstract: false, ContainsGenericParameters: false } &&
            typeof(IDatabaseProvider).IsAssignableFrom(type))
        .Select(type => (IDatabaseProvider)Activator.CreateInstance(type, nonPublic: true)!)
        .ToDictionary(provider => provider.Id, StringComparer.Ordinal);

    public static IDatabaseProvider Default { get; } = FindDefaultProvider();
    public static IReadOnlyList<IDatabaseProvider> All { get; } = Array.AsReadOnly(
        Providers.Values.OrderBy(provider => provider.Name, StringComparer.CurrentCulture).ToArray());

    public static IDatabaseProvider GetDatabase(string provider)
    {
        if (string.IsNullOrWhiteSpace(provider))
        {
            return Default;
        }
        return Providers.TryGetValue(provider, out var database)
            ? database
            : throw new InvalidOperationException($"Database provider '{provider}' is unavailable.");
    }

    public static IDatabaseProvider GetEditorDatabase(string? provider) =>
        provider != null && Providers.TryGetValue(provider, out var database)
            ? database
            : Default;

    private static IDatabaseProvider FindDefaultProvider()
    {
        var defaults = Providers.Values.Where(provider => provider.IsDefault).ToArray();
        return defaults.Length == 1
            ? defaults[0]
            : throw new InvalidOperationException("Register exactly one default database provider.");
    }

}
