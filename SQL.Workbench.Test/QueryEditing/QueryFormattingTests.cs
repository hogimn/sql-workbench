using SqlWorkbench.QueryEditing;
using Xunit;

namespace SqlWorkbench.QueryEditingTests;

public sealed class QueryFormattingTests
{
    [Fact]
    public void FormatLaysOutSelectStatement()
    {
        string formatted = QueryFormatting.Format("SELECT * FROM employees");

        Assert.Equal("SELECT\n  *\nFROM\n  employees", formatted.ReplaceLineEndings("\n"));
    }
}
