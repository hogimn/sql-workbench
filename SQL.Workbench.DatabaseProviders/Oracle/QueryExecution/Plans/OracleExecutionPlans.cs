using SqlWorkbench.DatabaseProviders.QueryExecution.Plans;
using Oracle.ManagedDataAccess.Client;

namespace SqlWorkbench.DatabaseProviders.Oracle.QueryExecution.Plans;

public static class OracleExecutionPlans
{
    public static bool IsMissingReadAccess(Exception error) => error is OracleException { Number: 942 or 1031 };

    public static async Task<ExecutionPlan> ReadAsync(string connectionString, string sql, CancellationToken cancellationToken)
    {
        string statementId = $"SW{Guid.NewGuid():N}"[..30];
        using var connection = new OracleConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        using var transaction = (OracleTransaction)await connection.BeginTransactionAsync(cancellationToken);

        using (var explain = connection.CreateCommand())
        {
            explain.Transaction = transaction;
            explain.CommandText = $"EXPLAIN PLAN SET STATEMENT_ID = '{statementId}' FOR {sql}";
            await explain.ExecuteNonQueryAsync(cancellationToken);
        }

        List<ExecutionPlanStep> steps;
        using (var readSteps = connection.CreateCommand())
        {
            readSteps.Transaction = transaction;
            readSteps.BindByName = true;
            readSteps.CommandText = """
                SELECT id, parent_id, operation, options, object_owner, object_name,
                       cardinality, cost, access_predicates, filter_predicates
                FROM plan_table
                WHERE statement_id = :statement_id
                ORDER BY id
                """;
            readSteps.Parameters.Add("statement_id", OracleDbType.Varchar2).Value = statementId;
            using var reader = await readSteps.ExecuteReaderAsync(cancellationToken);
            steps = await QueryResultReader.ReadAllAsync(reader, row => new ExecutionPlanStep(row.GetInt32(0),
                row.GetInt32OrNull(1), row.GetString(2), row.GetStringOrNull(3), row.GetStringOrNull(4),
                row.GetStringOrNull(5), row.GetDecimalOrNull(6), row.GetDecimalOrNull(7), row.GetStringOrNull(8),
                row.GetStringOrNull(9)), cancellationToken);
        }

        List<string> lines;
        using (var display = connection.CreateCommand())
        {
            display.Transaction = transaction;
            display.BindByName = true;
            display.CommandText = "SELECT plan_table_output FROM TABLE(DBMS_XPLAN.DISPLAY('PLAN_TABLE', :statement_id, 'TYPICAL'))";
            display.Parameters.Add("statement_id", OracleDbType.Varchar2).Value = statementId;
            using var reader = await display.ExecuteReaderAsync(cancellationToken);
            lines = await QueryResultReader.ReadAllAsync(reader,
                row => row.IsDBNull(0) ? "" : row.GetString(0), cancellationToken);
        }

        await transaction.RollbackAsync(CancellationToken.None);
        return new ExecutionPlan(BuildTree(steps), string.Join(Environment.NewLine, lines));
    }

    public static async Task<ExecutionPlan> ReadCursorAsync(OracleConnection connection, OracleTransaction? transaction,
        string marker, CancellationToken cancellationToken)
    {
        using var cursor = connection.CreateCommand();
        cursor.Transaction = transaction;
        cursor.BindByName = true;
        cursor.CommandText = """
            SELECT q.sql_id, q.child_number
            FROM v$session s
            JOIN v$sql q ON q.sql_id = s.prev_sql_id AND q.child_number = s.prev_child_number
            WHERE s.sid = TO_NUMBER(SYS_CONTEXT('USERENV', 'SID'))
              AND q.sql_text LIKE :sql_prefix
            """;
        cursor.Parameters.Add("sql_prefix", OracleDbType.Varchar2).Value = marker + "%";
        string sqlId;
        int childNumber;
        using (var reader = await cursor.ExecuteReaderAsync(cancellationToken))
        {
            if (!await reader.ReadAsync(cancellationToken))
            {
                throw new InvalidOperationException("Oracle could not identify this query's executed cursor.");
            }
            sqlId = reader.GetString(0);
            childNumber = reader.GetInt32(1);
        }

        using var readSteps = connection.CreateCommand();
        readSteps.Transaction = transaction;
        readSteps.BindByName = true;
        readSteps.CommandText = """
            SELECT id, parent_id, operation, options, object_owner, object_name,
                   cardinality, cost, access_predicates, filter_predicates, last_output_rows,
                   last_cr_buffer_gets + last_cu_buffer_gets
            FROM v$sql_plan_statistics_all
            WHERE sql_id = :sql_id AND child_number = :child_number
            ORDER BY id
            """;
        readSteps.Parameters.Add("sql_id", OracleDbType.Varchar2).Value = sqlId;
        readSteps.Parameters.Add("child_number", OracleDbType.Int32).Value = childNumber;
        List<ExecutionPlanStep> steps;
        using (var reader = await readSteps.ExecuteReaderAsync(cancellationToken))
        {
            steps = await QueryResultReader.ReadAllAsync(reader, row => new ExecutionPlanStep(row.GetInt32(0),
                row.GetInt32OrNull(1), row.GetString(2), row.GetStringOrNull(3), row.GetStringOrNull(4),
                row.GetStringOrNull(5), row.GetDecimalOrNull(6), row.GetDecimalOrNull(7), row.GetStringOrNull(8),
                row.GetStringOrNull(9), row.GetDecimalOrNull(10), row.GetDecimalOrNull(11), IsActual: true), cancellationToken);
        }

        using var display = connection.CreateCommand();
        display.Transaction = transaction;
        display.BindByName = true;
        display.CommandText = "SELECT plan_table_output FROM TABLE(DBMS_XPLAN.DISPLAY_CURSOR(:sql_id, :child_number, 'ALLSTATS LAST'))";
        display.Parameters.Add("sql_id", OracleDbType.Varchar2).Value = sqlId;
        display.Parameters.Add("child_number", OracleDbType.Int32).Value = childNumber;
        List<string> lines;
        using (var reader = await display.ExecuteReaderAsync(cancellationToken))
        {
            lines = await QueryResultReader.ReadAllAsync(reader,
                row => row.IsDBNull(0) ? "" : row.GetString(0), cancellationToken);
        }
        return new ExecutionPlan(BuildTree(steps), string.Join(Environment.NewLine, lines), IsActual: true);
    }

    internal static List<ExecutionPlanStep> BuildTree(IEnumerable<ExecutionPlanStep> steps)
    {
        var ordered = steps.ToArray();
        var byId = ordered.ToDictionary(step => step.Id);
        var roots = new List<ExecutionPlanStep>();
        foreach (var step in ordered)
        {
            if (step.ParentId is int parentId && parentId < step.Id && byId.TryGetValue(parentId, out var parent))
            {
                parent.Children.Add(step);
            }
            else
            {
                roots.Add(step);
            }
        }
        return roots;
    }

}
