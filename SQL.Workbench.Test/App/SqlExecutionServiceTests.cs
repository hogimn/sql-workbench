using System.IO;
using SqlWorkbench.Queries;
using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.QueryEditing;
using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;
using SqlWorkbench.Workspace;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed class SqlExecutionServiceTests
{
    private static readonly int[] ExpectedStarts = [1, 2];
    private static readonly string[] ExpectedSql = ["SELECT 1", "SELECT 2"];

    [Fact]
    public async Task RunsStatementsInOrderAndRecordsTheirResults()
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.ExecutionTests.");
        try
        {
            var history = new QueryHistoryStore(Path.Combine(directory.FullName, "history.json"));
            var service = new SqlExecutionService(new QueryHistoryRecorder(history, _ => { }));
            var session = new RecordingSession();
            var commands = new[]
            {
                new SqlCommandRequest(new SqlStatement("SELECT 1", SqlOperation.Read), []),
                new SqlCommandRequest(new SqlStatement("SELECT 2", SqlOperation.Read), [])
            };
            var starts = new List<int>();
            var results = new List<QueryResult>();

            await foreach (var result in service.RunStatementsAsync(session, commands,
                new Profile("Test", "localhost", "1521", "service", "user"), collectStatistics: false,
                starts.Add, CancellationToken.None))
            {
                results.Add(result);
            }

            Assert.Equal(ExpectedStarts, starts);
            Assert.Equal(ExpectedSql, session.ExecutedSql);
            Assert.Equal(2, results.Count);
            Assert.Equal(2, history.Read().Length);
            Assert.All(history.Read(), entry => Assert.Equal("Succeeded", entry.Outcome));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task StatisticsModeExecutesWithPlan()
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.PlanExecutionTests.");
        try
        {
            var history = new QueryHistoryStore(Path.Combine(directory.FullName, "history.json"));
            var service = new SqlExecutionService(new QueryHistoryRecorder(history, _ => { }));
            var session = new RecordingSession();
            var commands = new[] { new SqlCommandRequest(new SqlStatement("SELECT 1", SqlOperation.Read), []) };

            await foreach (var _ in service.RunStatementsAsync(session, commands,
                new Profile("Test", "localhost", "1521", "service", "user"), collectStatistics: true,
                _ => { }, CancellationToken.None))
            {
            }

            Assert.Equal(1, session.StatisticsExecutions);
            Assert.Equal(0, session.RegularExecutions);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task CanceledExecutionDoesNotStartTheNextStatement()
    {
        string historyPath = Path.Combine(Path.GetTempPath(), $"SqlWorkbench.{Guid.NewGuid():N}.history.json");
        var history = new QueryHistoryStore(historyPath);
        var service = new SqlExecutionService(new QueryHistoryRecorder(history, _ => { }));
        var session = new RecordingSession();
        var commands = new[] { new SqlCommandRequest(new SqlStatement("SELECT 1", SqlOperation.Read), []) };
        var starts = new List<int>();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in service.RunStatementsAsync(session, commands,
                new Profile("Test", "localhost", "1521", "service", "user"), collectStatistics: false,
                starts.Add, cancellation.Token))
            {
            }
        });

        Assert.Empty(starts);
        Assert.Empty(session.ExecutedSql);
        Assert.Empty(history.Read());
    }

    private sealed class RecordingSession : IQuerySession
    {
        public List<string> ExecutedSql { get; } = [];
        public int RegularExecutions { get; private set; }
        public int StatisticsExecutions { get; private set; }

        public Task<QueryResult> ExecuteAsync(SqlStatement statement, IReadOnlyList<QueryParameter> binds,
            CancellationToken cancellationToken)
        {
            RegularExecutions++;
            ExecutedSql.Add(statement.Text);
            return Task.FromResult(new QueryResult(null, false, null));
        }

        public Task<QueryResult> ExecuteWithPlanAsync(SqlStatement statement, IReadOnlyList<QueryParameter> binds,
            CancellationToken cancellationToken)
        {
            StatisticsExecutions++;
            ExecutedSql.Add(statement.Text);
            return Task.FromResult(new QueryResult(null, false, null));
        }

        public void Dispose()
        {
        }
    }
}
