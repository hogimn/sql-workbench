using SqlWorkbench.DatabaseProviders.Contracts;

namespace SqlWorkbench.Editor;

internal static class CompletionSuggestions
{
    private const int DatabaseObjectPriority = 2;
    private const int SchemaPriority = 3;
    private const int CommonTableExpressionPriority = 4;
    private const int ColumnPriority = 5;
    private const int TypeMemberPriority = 5;
    private const int ForeignKeyJoinPriority = 10;

    private static readonly SqlCompletionItem[] SqlTemplates =
    [
        new("select-all", "SELECT * FROM ", "Template · Select all columns"),
        new("select-count", "SELECT COUNT(*) FROM ", "Template · Count rows"),
        new("select-distinct", "SELECT DISTINCT ", "Template · Select distinct values"),
        new("with-query", "WITH source AS (\n    SELECT * FROM \n)\nSELECT * FROM source", "Template · Common table expression")
    ];

    public static async Task<IReadOnlyList<SqlCompletionItem>> FindAsync(SqlCompletionContext context, ISqlDialect dialect,
        IDatabaseMetadata metadata, TabConnection? connection, string? schema, IReadOnlyList<string> schemas,
        IReadOnlyList<DatabaseObject> tables)
    {
        if (context.BindSuggestions is { } variables)
        {
            return Filter(context, variables.Select(name => new SqlCompletionItem(name, name, "Bind variable")));
        }

        var comparer = dialect.IdentifierComparer;
        var sources = context.Sources.Where(source => context.Qualifier == null ||
            (comparer.Equals(source.Alias, context.Qualifier) &&
             (context.QualifierOwner == null || comparer.Equals(source.Table?.Schema, context.QualifierOwner)))).ToArray();
        var items = new List<SqlCompletionItem>();
        if (!context.ObjectPosition && sources.Length > 0)
        {
            await AddColumnsAsync(items, sources, dialect, connection, qualifyAmbiguousColumns: context.Qualifier == null);
        }

        if (connection != null)
        {
            await AddTypeMembersAsync(items, context, dialect, metadata, connection);
            if (context.JoinPosition)
            {
                await AddJoinsAsync(items, sources, dialect, connection);
            }
        }

        if (context.Qualifier == null)
        {
            items.AddRange(context.LocalObjects.Select(name =>
                new SqlCompletionItem(name, dialect.FormatIdentifier(name), "Common table expression", CommonTableExpressionPriority)));
            items.AddRange(schemas.Select(name =>
                new SqlCompletionItem(name, dialect.FormatIdentifier(name) + ".", "Schema", SchemaPriority)));
            items.AddRange(dialect.CompletionKeywords.Select(word => new SqlCompletionItem(word, word, "SQL keyword")));
            items.AddRange(SqlTemplates);
            if (!context.ObjectPosition)
            {
                items.AddRange(dialect.ExpressionSuggestions());
            }

            var objects = connection != null && schema != null && (context.ObjectPosition || context.Prefix.Length > 0)
                ? await metadata.FindCompletionObjectsAsync(connection.ConnectionString, schema, context.Prefix)
                : tables;
            items.AddRange(objects.Where(item => !context.ObjectPosition || IsRowSource(item))
                .Select(item => new SqlCompletionItem(item.Name, dialect.FormatQualifiedName(item), item.Type, DatabaseObjectPriority)));
        }
        else if ((sources.Length == 0 || context.ObjectPosition) && connection != null && context.QualifierOwner == null)
        {
            await AddQualifiedItemsAsync(items, context, dialect, connection, schemas, tables);
        }
        return Filter(context, items);
    }

    private static async Task AddQualifiedItemsAsync(List<SqlCompletionItem> items, SqlCompletionContext context,
        ISqlDialect dialect, TabConnection connection, IReadOnlyList<string> schemas, IReadOnlyList<DatabaseObject> tables)
    {
        var database = connection.Database;
        string qualifier = context.Qualifier!;
        string? schema = schemas.FirstOrDefault(name => dialect.IdentifierComparer.Equals(name, qualifier));
        if (schema != null || context.ObjectPosition)
        {
            var objects = await database.Metadata.FindCompletionObjectsAsync(connection.ConnectionString, schema ?? qualifier, context.Prefix);
            items.AddRange(objects.Where(item => !context.ObjectPosition || IsRowSource(item))
                .Select(item => new SqlCompletionItem(item.Name, dialect.FormatIdentifier(item.Name), item.Type, DatabaseObjectPriority)));
        }
        else if (tables.FirstOrDefault(item => dialect.IdentifierComparer.Equals(item.Name, qualifier)) is { } table)
        {
            var columns = await connection.ReadColumnsAsync(table);
            items.AddRange(columns.Select(column => new SqlCompletionItem(column.Name, dialect.FormatIdentifier(column.Name), column.Type)));
        }
    }

    private static async Task AddTypeMembersAsync(List<SqlCompletionItem> items, SqlCompletionContext context,
        ISqlDialect dialect, IDatabaseMetadata metadata, TabConnection? connection)
    {
        if (connection == null || context.QualifierOwner is not { } alias || context.Qualifier is not { } field ||
            context.Sources.FirstOrDefault(source => dialect.IdentifierComparer.Equals(source.Alias, alias))?.Table is not { } table)
        {
            return;
        }

        var columns = await metadata.ReadColumnsAsync(connection.ConnectionString, table);
        var composite = columns.FirstOrDefault(column => dialect.IdentifierComparer.Equals(column.Name, field));
        if (composite is not { TypeOwner: { } typeOwner })
        {
            return;
        }

        var members = await metadata.ReadTypeMembersAsync(connection.ConnectionString, typeOwner, composite.Type);
        items.AddRange(members.Select(member =>
            new SqlCompletionItem(member.Name, dialect.FormatIdentifier(member.Name), member.Type, TypeMemberPriority)));
    }

    private static async Task AddColumnsAsync(List<SqlCompletionItem> items, IReadOnlyList<SqlCompletionSource> sources,
        ISqlDialect dialect, TabConnection? connection, bool qualifyAmbiguousColumns)
    {
        var columnLists = await Task.WhenAll(sources.Select(async source =>
            (Source: source, Columns: await ReadSourceColumnsAsync(source, connection))));
        var columns = columnLists.SelectMany(result => result.Columns.Select(column => (result.Source, column.Name, column.Kind)));
        foreach (var group in columns.GroupBy(column => column.Name, dialect.IdentifierComparer))
        {
            int nearestScope = group.Min(column => column.Source.OuterLevels);
            var visibleColumns = group.Where(column => column.Source.OuterLevels == nearestScope).ToArray();
            bool ambiguous = qualifyAmbiguousColumns && visibleColumns.Length > 1;
            foreach (var (source, columnName, kind) in visibleColumns)
            {
                string name = dialect.FormatIdentifier(columnName);
                string insertion = ambiguous ? $"{source.Reference}.{name}" : name;
                string sourceLabel = source.Table is { } table ? dialect.FormatQualifiedName(table) : source.Alias;
                items.Add(new SqlCompletionItem(columnName, insertion,
                    $"{sourceLabel} · {kind}", ColumnPriority, ambiguous ? $"{columnName}  ·  {source.Alias}" : null));
            }
        }
    }

    private static async Task<IEnumerable<(string Name, string Kind)>> ReadSourceColumnsAsync(
        SqlCompletionSource source, TabConnection? connection)
    {
        if (source.Table is { } table && connection != null)
        {
            var columns = await connection.ReadColumnsAsync(table);
            return columns.Select(column => (column.Name, column.Type));
        }
        return source.ProjectedColumns.Select(column => (column, "Query column"));
    }

    private static async Task AddJoinsAsync(List<SqlCompletionItem> items, IReadOnlyList<SqlCompletionSource> sources,
        ISqlDialect dialect, TabConnection connection)
    {
        var localSources = sources.Where(source => source.OuterLevels == 0).ToArray();
        if (localSources.Length < 2 || localSources[^1].Table is not { } right)
        {
            return;
        }

        var database = connection.Database;
        var joined = localSources[^1];
        foreach (var source in localSources.Take(localSources.Length - 1))
        {
            if (source.Table is not { } left)
            {
                continue;
            }
            var keys = await database.Metadata.FindJoinColumnsAsync(connection.ConnectionString, left, right);
            foreach (var key in keys.GroupBy(column => column.Name))
            {
                string expression = string.Join(" AND ", key.Select(column =>
                    $"{source.Reference}.{dialect.FormatIdentifier(column.Left)} = {joined.Reference}.{dialect.FormatIdentifier(column.Right)}"));
                items.Add(new SqlCompletionItem(expression, expression, $"Foreign key · {key.Key}", ForeignKeyJoinPriority));
            }
        }
    }

    private static bool IsRowSource(DatabaseObject item) =>
        item.Type is "TABLE" or "VIEW" or "MATERIALIZED VIEW" or "SYNONYM";

    private static IReadOnlyList<SqlCompletionItem> Filter(SqlCompletionContext context, IEnumerable<SqlCompletionItem> items) =>
        [.. items.Where(item => item.Text.StartsWith(context.Prefix, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(item => item.Priority).ThenBy(item => item.Text, StringComparer.OrdinalIgnoreCase)
            .DistinctBy(item => item.Insertion, StringComparer.Ordinal).Take(150)];
}
