using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;
using SqlWorkbench.Queries;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed class BindParameterInputTests
{
    [Fact]
    public void BuildsTextNumberDateAndNullParameters()
    {
        var text = new BindParameterInput("name") { Text = "Ada" };
        var number = new BindParameterInput("count") { Kind = BindValueKind.Number, Text = "12.5" };
        var date = new BindParameterInput("started") { Kind = BindValueKind.Date, Text = "2026-12-29" };
        var nullValue = new BindParameterInput("optional") { Kind = BindValueKind.Number, IsNull = true };

        Assert.Equal(new QueryParameter("name", BindValueKind.Text, "Ada"), text.Build());
        Assert.Equal(new QueryParameter("count", BindValueKind.Number, 12.5m), number.Build());
        Assert.Equal(new QueryParameter("started", BindValueKind.Date, new DateTime(2026, 12, 29)), date.Build());
        Assert.Equal(new QueryParameter("optional", BindValueKind.Number, DBNull.Value), nullValue.Build());
    }

    [Theory]
    [InlineData(BindValueKind.Number, "not a number", ":amount: enter a number using a decimal point.")]
    [InlineData(BindValueKind.Date, "12/29/2026", ":amount: enter a date as YYYY-MM-DD.")]
    public void RejectsInvalidNumberAndDateValues(BindValueKind kind, string value, string message)
    {
        var input = new BindParameterInput("amount") { Kind = kind, Text = value };

        var error = Assert.Throws<InvalidOperationException>(() => input.Build());

        Assert.Equal(message, error.Message);
    }

}
