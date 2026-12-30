using System.IO;
using System.Linq;
using SqlWorkbench.Editor;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed class SqlScriptFileStoreTests
{
    [Fact]
    public void ReadReturnsScriptTextAndDetectsExternalChanges()
    {
        using var directory = new TemporaryDirectory();
        string path = Path.Combine(directory.Path, "query.sql");
        File.WriteAllText(path, "select 1;");

        OpenedScriptFile opened = SqlScriptFileStore.Read(path);

        Assert.Equal("select 1;", opened.Text);
        Assert.Equal(File.GetLastWriteTimeUtc(path), opened.LastWriteTimeUtc);
        Assert.False(SqlScriptFileStore.HasChangedOnDisk(path, opened.LastWriteTimeUtc));

        File.SetLastWriteTimeUtc(path, opened.LastWriteTimeUtc.AddMinutes(1));
        Assert.True(SqlScriptFileStore.HasChangedOnDisk(path, opened.LastWriteTimeUtc));

        File.Delete(path);
        Assert.True(SqlScriptFileStore.HasChangedOnDisk(path, opened.LastWriteTimeUtc));
        Assert.True(SqlScriptFileStore.HasChangedOnDisk(path, savedTime: null));
    }

    [Fact]
    public void WriteReplacesScriptWithoutBomAndReturnsTheSavedTime()
    {
        using var directory = new TemporaryDirectory();
        string path = Path.Combine(directory.Path, "query.sql");
        File.WriteAllText(path, "old text");

        DateTime savedTime = SqlScriptFileStore.Write(path, "select 'new text';");

        byte[] contents = File.ReadAllBytes(path);
        Assert.Equal("select 'new text';", File.ReadAllText(path));
        Assert.False(contents.Take(3).SequenceEqual(new byte[] { 0xEF, 0xBB, 0xBF }));
        Assert.Equal(File.GetLastWriteTimeUtc(path), savedTime);
        Assert.Empty(Directory.GetFiles(directory.Path, ".sql-workbench-*.tmp"));
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        public TemporaryDirectory() => Directory.CreateDirectory(Path);

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
