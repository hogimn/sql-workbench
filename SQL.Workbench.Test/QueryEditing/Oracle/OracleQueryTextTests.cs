using SqlWorkbench.QueryEditing;
using SqlWorkbench.DatabaseProviders.Contracts;
using SqlWorkbench.QueryEditing.Oracle;
using Xunit;

namespace SqlWorkbench.QueryEditingTests.Oracle;

public sealed class OracleQueryTextTests
{
    private static readonly string[] ExpectedBindNames = ["value", "limit"];

    [Fact]
    public void SelectAllQuotesOracleSchemaAndReservedTableName()
    {
        var table = new DatabaseObject("Sales", "SELECT", "TABLE");

        ISqlDialect dialect = new OracleDialect();
        Assert.Equal("SELECT * FROM \"Sales\".\"SELECT\"", dialect.SelectAll(table));
    }

    [Fact]
    public void BindNamesIgnoreQuotedTextCommentsAndCaseInsensitiveDuplicates()
    {
        const string sql = "SELECT :value, :VALUE, :limit, ':fake', q'[:other]' FROM dual /* :comment */";
        Assert.Equal(ExpectedBindNames, OracleQueryText.BindNames(sql));
    }

    [Fact]
    public void FindsTablesThroughJoinsAndCtesWithoutReadingCommentsOrStrings()
    {
        const string sql = """
            WITH active_employees AS (SELECT employee_id FROM hr.employees),
                 department_rows AS (SELECT department_id FROM departments)
            SELECT 'FROM fake_table'
            FROM active_employees e
            JOIN department_rows d ON d.department_id = e.employee_id
            JOIN "Sales"."Order Details" o ON o.employee_id = e.employee_id
            WHERE e.employee_id > 0 -- JOIN hidden_table
            """;

        Assert.Equal(
            [new SqlObjectReference("EMPLOYEES", "HR"), new SqlObjectReference("DEPARTMENTS"),
                new SqlObjectReference("Order Details", "Sales")],
            OracleQueryText.FindObjectReferences(sql));
    }

    [Fact]
    public void FindsMergeTargetAndSourceWithoutTreatingUpdateSetAsATable()
    {
        const string sql = """
            MERGE INTO hr.employees e
            USING hr.departments d ON d.department_id = e.department_id
            WHEN MATCHED THEN UPDATE SET e.department_id = d.department_id
            """;

        Assert.Equal([new SqlObjectReference("EMPLOYEES", "HR"), new SqlObjectReference("DEPARTMENTS", "HR")],
            OracleQueryText.FindObjectReferences(sql));
    }

}
