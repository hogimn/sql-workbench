using SqlWorkbench.Workspace;
using Xunit;

namespace SqlWorkbench.WorkspaceTests;

public sealed class QueryHistoryTests
{
    private static readonly Profile Demo = new("Demo", "localhost", "1521", "FREEPDB1", "demo", "placeholder");

    [Fact]
    public void HistoryKeepsTheMostRecentHundredEntriesAndSurvivesReload()
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.History.");
        try
        {
            string path = Path.Combine(directory.FullName, "history.json");
            var history = new QueryHistoryStore(path);
            Assert.Empty(history.Read());

            for (int index = 102; index >= 0; index--)
            {
                history.Append(new QueryHistoryEntry(DateTime.UnixEpoch.AddSeconds(index), Demo with { ProtectedPassword = null },
                    $"SELECT {index} FROM dual", "Succeeded", TimeSpan.Zero));
            }

            var entries = new QueryHistoryStore(path).Read();
            Assert.Equal(100, entries.Length);
            Assert.Equal("SELECT 102 FROM dual", entries[0].Sql);
            Assert.Equal("SELECT 3 FROM dual", entries[^1].Sql);
            Assert.Equal("Demo · localhost:1521/FREEPDB1 · demo", entries[0].Target);
            Assert.Equal(new string('a', 140) + "…", (entries[0] with { Sql = new string('a', 145) + "\nSELECT 1" }).Preview);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ExecutionHistoryRecordsSuccessFailureAndCancellationWithoutSavedPassword()
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.History.");
        try
        {
            var history = new QueryHistoryStore(Path.Combine(directory.FullName, "history.json"));
            var recorder = new QueryHistoryRecorder(history, message => throw new InvalidOperationException(message));

            Assert.Equal(42, await recorder.RecordAsync(Demo, "success", () => Task.FromResult(42), CancellationToken.None));
            await Assert.ThrowsAsync<InvalidOperationException>(() => recorder.RecordAsync<int>(Demo, "failure",
                () => throw new InvalidOperationException("Query failed."), CancellationToken.None));
            var canceled = new CancellationToken(canceled: true);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                recorder.RecordAsync(Demo, "cancel", () => Task.FromCanceled<int>(canceled), canceled));

            var entries = history.Read().ToDictionary(entry => entry.Sql);
            Assert.Equal("Succeeded", entries["success"].Outcome);
            Assert.Equal("Failed", entries["failure"].Outcome);
            Assert.Equal("Canceled", entries["cancel"].Outcome);
            Assert.All(entries.Values, entry => Assert.Null(entry.Connection.ProtectedPassword));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task CorruptHistoryIsReportedWithoutChangingTheQueryResult()
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.History.");
        try
        {
            string path = Path.Combine(directory.FullName, "history.json");
            File.WriteAllText(path, "{");
            var errors = new List<string>();
            var recorder = new QueryHistoryRecorder(new QueryHistoryStore(path), errors.Add);

            Assert.Equal(9, await recorder.RecordAsync(Demo, "SELECT 9", () => Task.FromResult(9), CancellationToken.None));
            Assert.StartsWith("Could not save query history.", Assert.Single(errors), StringComparison.Ordinal);
            Assert.Equal("{", File.ReadAllText(path));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
