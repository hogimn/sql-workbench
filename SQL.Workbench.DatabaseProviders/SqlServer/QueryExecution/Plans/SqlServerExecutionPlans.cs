using System.Globalization;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using SqlWorkbench.DatabaseProviders.QueryExecution.Plans;

namespace SqlWorkbench.DatabaseProviders.SqlServer.QueryExecution.Plans;

public static class SqlServerExecutionPlans
{
    private static readonly XNamespace ShowPlan = "http://schemas.microsoft.com/sqlserver/2004/07/showplan";

    public static async Task<ExecutionPlan> ReadEstimatedAsync(string connectionString, string sql, CancellationToken cancellationToken)
    {
        var settings = new SqlConnectionStringBuilder(connectionString) { Pooling = false };
        using var connection = new SqlConnection(settings.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        using var command = connection.CreateCommand();
        command.CommandText = "SET SHOWPLAN_XML ON;";
        await command.ExecuteNonQueryAsync(cancellationToken);
        command.CommandText = sql;
        string xml = await command.ExecuteScalarAsync(cancellationToken) as string
            ?? throw new InvalidOperationException("SQL Server returned no estimated execution plan.");
        return Parse(xml, isActual: false);
    }

    internal static async Task<QueryResult> ReadActualAsync(SqlCommand command, int maxRows, CancellationToken cancellationToken)
    {
        command.CommandText = $"SET STATISTICS XML ON;\n{command.CommandText}\n;SET STATISTICS XML OFF;";
        using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = QueryResultReader.CreateTable(reader);
        try
        {
            bool truncated = await QueryResultReader.ReadRowsForPlanAsync(reader, rows, maxRows, cancellationToken);

            if (await reader.NextResultAsync(cancellationToken) && await reader.ReadAsync(cancellationToken))
            {
                var plan = Parse(reader.GetString(0), isActual: true);
                return new QueryResult(rows, truncated, null, Plan: plan);
            }
            return new QueryResult(rows, truncated, null);
        }
        catch
        {
            rows.Dispose();
            throw;
        }
    }

    internal static ExecutionPlan Parse(string xml, bool isActual)
    {
        var document = XDocument.Parse(xml);
        var roots = ReadOperators(document, null, isActual);
        return new ExecutionPlan(roots, document.ToString(), isActual);
    }

    private static List<ExecutionPlanStep> ReadOperators(XContainer container, int? parentId, bool isActual)
    {
        var steps = new List<ExecutionPlanStep>();
        foreach (var element in container.Elements())
        {
            if (element.Name != ShowPlan + "RelOp")
            {
                steps.AddRange(ReadOperators(element, parentId, isActual));
                continue;
            }

            int id = (int?)element.Attribute("NodeId") ?? 0;
            var detail = element.Elements().FirstOrDefault(child => child.Elements(ShowPlan + "Object").Any());
            var databaseObject = detail?.Element(ShowPlan + "Object");
            var counters = element.Element(ShowPlan + "RunTimeInformation")?.Elements(ShowPlan + "RunTimeCountersPerThread");
            var step = new ExecutionPlanStep(id, parentId, (string?)element.Attribute("PhysicalOp") ?? "Operator", null,
                (string?)databaseObject?.Attribute("Schema"), (string?)databaseObject?.Attribute("Table"),
                Number(element, "EstimateRows"), Number(element, "EstimatedTotalSubtreeCost"),
                detail?.Element(ShowPlan + "SeekPredicates")?.ToString(),
                (string?)element.Elements().Elements(ShowPlan + "Predicate").Elements(ShowPlan + "ScalarOperator")
                    .FirstOrDefault()?.Attribute("ScalarString"),
                counters?.Sum(counter => Number(counter, "ActualRows")), IsActual: isActual);
            step.Children.AddRange(ReadOperators(element, id, isActual));
            steps.Add(step);
        }
        return steps;
    }

    private static decimal? Number(XElement element, string name) =>
        decimal.TryParse((string?)element.Attribute(name), NumberStyles.Float, CultureInfo.InvariantCulture, out decimal value)
            ? value : null;
}
