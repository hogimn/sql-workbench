using SqlWorkbench.Connections;
using SqlWorkbench.Editor;
using SqlWorkbench.DatabaseProviders;
using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.QueryEditing;
using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;
using SqlWorkbench.Workspace;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed class CompletionSuggestionsTests
{
    private static readonly IDatabaseProvider Oracle = DatabaseProviderCatalog.Default;

    [Theory]
    [InlineData("Oracle", "SELECT 42 AS id FROM dual", "ID")]
    [InlineData("SQL Server", "SELECT 42 AS id", "id")]
    public async Task ShowsProjectedAliasColumnsThroughTheSameCompletionPath(
        string provider, string projection, string expectedInsertion)
    {
        var database = DatabaseProviderCatalog.GetDatabase(provider);
        string sql = $"WITH numbers AS ({projection}) SELECT n. FROM numbers n";
        int caret = sql.IndexOf("n. FROM", StringComparison.Ordinal) + 2;
        var dialect = SqlDialectCatalog.Get(database.Name);
        var context = dialect.GetCompletionContext(sql, caret, null);
        Assert.NotNull(context);

        var items = await CompletionSuggestions.FindAsync(context, dialect, database.Metadata, null, null, [], []);
        Assert.Equal(expectedInsertion, Assert.Single(items).Insertion);
    }

    [Fact]
    public async Task ReturnsBindSuggestionsWithoutAddingOtherCompletions()
    {
        var context = new SqlCompletionContext(0, 6, ":value", null, null, [], [], false,
            BindSuggestions: [":value"]);

        var dialect = SqlDialectCatalog.Get(Oracle.Name);
        var items = await CompletionSuggestions.FindAsync(context, dialect, Oracle.Metadata, null, null, [], []);

        Assert.Equal(":value", Assert.Single(items).Insertion);
    }

    [Fact]
    public async Task QualifiesAmbiguousProjectedColumns()
    {
        var context = new SqlCompletionContext(0, 2, "id", null, null,
        [
            new SqlCompletionSource("left_side", null, ["id"], "left_side"),
            new SqlCompletionSource("right_side", null, ["id"], "right_side")
        ], [], false);

        var dialect = SqlDialectCatalog.Get(Oracle.Name);
        var items = await CompletionSuggestions.FindAsync(context, dialect, Oracle.Metadata, null, null, [], []);

        Assert.Equal(2, items.Count);
        Assert.Contains(items, item => item.Insertion == "left_side.\"id\"");
        Assert.Contains(items, item => item.Insertion == "right_side.\"id\"");
    }

    [Fact]
    public async Task ObjectPositionDoesNotSuggestSequencesAsRowSources()
    {
        var context = new SqlCompletionContext(0, 0, "", null, null, [], [], ObjectPosition: true);
        var tables = new[]
        {
            new DatabaseObject("HR", "EMPLOYEES", "TABLE"),
            new DatabaseObject("HR", "EMPLOYEE_IDS", "SEQUENCE")
        };

        var dialect = SqlDialectCatalog.Get(Oracle.Name);
        var items = await CompletionSuggestions.FindAsync(context, dialect, Oracle.Metadata, null, null, [], tables);

        Assert.Contains(items, item => item.Text == "EMPLOYEES");
        Assert.DoesNotContain(items, item => item.Text == "EMPLOYEE_IDS");
    }

    [Fact]
    public async Task ConvertsDatabaseTypeMembersIntoCompletionItems()
    {
        var metadata = new CompositeTypeMetadata();
        var connection = new TabConnection(
            new Profile("Test", "localhost", "1521", "FREEPDB1", "WORKBENCH", Provider: "Oracle"), "test");
        var context = new SqlCompletionContext(0, 1, "C", "ADDRESS", "E",
            [new SqlCompletionSource("E", new DatabaseObject("WORKBENCH_DEMO", "EMPLOYEES", "TABLE"), [], "E")],
            [], ObjectPosition: true);
        var dialect = SqlDialectCatalog.Get("Oracle");

        var items = await CompletionSuggestions.FindAsync(context, dialect, metadata, connection, null, [], []);

        var item = Assert.Single(items);
        Assert.Equal("CITY", item.Text);
        Assert.Equal("CITY", item.Insertion);
        Assert.Equal("VARCHAR2", item.Detail);
        Assert.Equal("WORKBENCH_DEMO", metadata.TypeOwner);
        Assert.Equal("ADDRESS_T", metadata.TypeName);
    }

    private sealed class CompositeTypeMetadata : IDatabaseMetadata
    {
        public string? TypeOwner { get; private set; }
        public string? TypeName { get; private set; }

        public Task<List<string>> ReadSchemasAsync(string connectionString) => Task.FromResult<List<string>>([]);
        public Task<List<DatabaseObject>> ReadObjectsAsync(string connectionString, string schema) =>
            Task.FromResult<List<DatabaseObject>>([]);
        public Task<List<ColumnInfo>> ReadColumnsAsync(string connectionString, DatabaseObject item) =>
            Task.FromResult<List<ColumnInfo>>([new("ADDRESS", "ADDRESS_T", "Y", null, null, null, "WORKBENCH_DEMO")]);
        public Task<List<DatabaseObject>> FindCompletionObjectsAsync(string connectionString, string schema, string prefix) =>
            Task.FromResult<List<DatabaseObject>>([]);
        public Task<List<(string Name, string Left, string Right)>> FindJoinColumnsAsync(
            string connectionString, DatabaseObject left, DatabaseObject right) =>
            Task.FromResult<List<(string Name, string Left, string Right)>>([]);
        public Task<List<DatabaseTypeMember>> ReadTypeMembersAsync(string connectionString, string typeOwner, string typeName)
        {
            TypeOwner = typeOwner;
            TypeName = typeName;
            return Task.FromResult<List<DatabaseTypeMember>>([new("CITY", "VARCHAR2")]);
        }
    }
}
