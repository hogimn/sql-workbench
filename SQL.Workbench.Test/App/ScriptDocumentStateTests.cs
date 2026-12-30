using SqlWorkbench.Editor;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed class ScriptDocumentStateTests
{
    [Fact]
    public void UsesDefaultTitleUntilAFileOrCustomTitleIsSet()
    {
        var document = new ScriptDocumentState("SELECT 1", "Query 1");

        Assert.Equal("Query 1", document.Title);

        document.SetDefaultTitle("Untitled query");

        Assert.Equal("Untitled query", document.Title);
        document.SetCustomTitle("Review query");
        Assert.Equal("Review query", document.Title);
    }

    [Fact]
    public void FileNameBecomesTitleAndSavedTextBecomesBaseline()
    {
        var document = new ScriptDocumentState("SELECT 1", "Query 1");
        var savedAt = new DateTime(2026, 12, 29, 12, 0, 0);

        document.SetFile("queries/report.sql", savedAt, "SELECT 2");

        Assert.Equal("report.sql", document.Title);
        Assert.Equal("queries/report.sql", document.Path);
        Assert.Equal(savedAt, document.LastWriteTime);
        Assert.False(document.HasUnsavedChanges("SELECT 2"));
        Assert.True(document.HasUnsavedChanges("SELECT 3"));
    }

    [Fact]
    public void BlankCustomTitleClearsOverrideAndRestoringUntitledFileUsesDefaultTitle()
    {
        var document = new ScriptDocumentState("SELECT 1", "Query 1");
        document.SetFile("queries/report.sql", null, "SELECT 1");
        document.SetCustomTitle("Review query");
        document.SetCustomTitle("  ");

        Assert.Equal("report.sql", document.Title);

        document.SetFile(null, null, "SELECT 1");

        Assert.Equal("Query 1", document.Title);
        Assert.Null(document.Path);
        Assert.Null(document.LastWriteTime);
    }
}
