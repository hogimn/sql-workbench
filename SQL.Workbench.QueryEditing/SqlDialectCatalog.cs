namespace SqlWorkbench.QueryEditing;

public static class SqlDialectCatalog
{
    private static readonly Dictionary<string, ISqlDialect> Dialects =
        typeof(SqlDialectCatalog).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false, ContainsGenericParameters: false } &&
                typeof(ISqlDialect).IsAssignableFrom(type))
            .Select(type => (ISqlDialect)Activator.CreateInstance(type, nonPublic: true)!)
            .ToDictionary(dialect => dialect.ProviderId, StringComparer.OrdinalIgnoreCase);

    public static ISqlDialect Get(string providerName) => Dialects.TryGetValue(providerName, out var dialect)
        ? dialect
        : throw new InvalidOperationException($"No SQL dialect is registered for '{providerName}'.");

}
