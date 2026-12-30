using SqlWorkbench.DatabaseProviders;
using SqlWorkbench.Queries;
using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.QueryEditing;
using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed class SqlRunRequestTests
{
    private static readonly string[] ExpectedBindNames = ["First", "Second"];
    private static readonly string[] FirstStatementBinds = ["First"];

    [Fact]
    public void ScriptCollectsUniqueBindsAndAssignsThemToTheirStatements()
    {
        var dialect = SqlDialectCatalog.Get(DatabaseProviderCatalog.Default.Name);
        var request = SqlRunRequest.Prepare(
            "SELECT :First FROM dual; SELECT :first, :Second FROM dual;", 0, "", SqlRunMode.Script, dialect);
        var values = new Dictionary<string, QueryParameter>(StringComparer.OrdinalIgnoreCase)
        {
            ["First"] = new("First", BindValueKind.Number, 1),
            ["Second"] = new("Second", BindValueKind.Number, 2)
        };

        var commands = request.CreateCommands(values);

        Assert.True(request.IsScript);
        Assert.Equal(ExpectedBindNames, request.BindNames);
        Assert.Equal(2, commands.Count);
        Assert.Equal(FirstStatementBinds, commands[0].Binds.Select(bind => bind.Name));
        Assert.Equal(ExpectedBindNames, commands[1].Binds.Select(bind => bind.Name));
    }

    [Fact]
    public void StatisticsRequireAReadableStatement()
    {
        var dialect = SqlDialectCatalog.Get(DatabaseProviderCatalog.Default.Name);

        var error = Assert.Throws<InvalidOperationException>(() =>
            SqlRunRequest.Prepare("UPDATE employees SET salary = 1", 0, "", SqlRunMode.StatementWithStatistics, dialect));

        Assert.Contains("SELECT", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EveryDatabaseProviderHasAMatchingDialect()
    {
        foreach (var provider in DatabaseProviderCatalog.All)
        {
            Assert.Equal(provider.Id, SqlDialectCatalog.Get(provider.Id).ProviderId);
        }
    }
}
