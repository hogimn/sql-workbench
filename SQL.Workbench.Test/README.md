# SQL Workbench tests

From the repository root on Windows with the .NET 10 SDK:

```powershell
dotnet build SQL.Workbench.slnx
dotnet test SQL.Workbench.slnx --no-build --collect "XPlat Code Coverage" --settings SQL.Workbench.Test/Coverage.runsettings --results-directory TestResults
```

Run a single component by passing its directory to `dotnet test`.

Windows CI uses SQL Server LocalDB and requires the WPF execution plan and paging test to pass. It checks line coverage against the database-free thresholds of 55% for App, 40% for DatabaseProviders, 73% for QueryEditing, and 93% for Workspace. It also builds an isolated copy with a test provider and dialect to verify automatic discovery, profile reload, query execution, and fetch cancellation. Run that check locally with `./SQL.Workbench.Test/Test-ProviderExtension.ps1`.

To run the Oracle WPF smoke job, register a self-hosted Windows runner with the `sql-workbench-oracle` label. Run the agent in an interactive Windows desktop session and make the Oracle demo available on that machine at `localhost:15219`. From the default branch, dispatch **Tests** with **Run WPF smoke tests on the Windows runner with the Oracle demo** enabled. Both Oracle smoke scenarios must pass.

The Linux integration job runs both demo databases together. It requires the recovery, query interruption, paging interruption, and lost commit response tests to pass for both providers and DatabaseProviders to reach 70% line coverage. Coverage excludes generated files under `obj`. The check uses the highest reported coverage for each assembly across the test reports.

On Windows with SQL Server LocalDB installed, the SQL Server session and plan tests can run against the local `master` database and bring App and DatabaseProviders above 70% line coverage. The tests use temporary table names and remove their test tables. Run:

```powershell
$env:SQL_WORKBENCH_SQLSERVER_CONNECTION = 'Data Source=(localdb)\MSSQLLocalDB;Initial Catalog=master;Integrated Security=True;TrustServerCertificate=True;ConnectRetryCount=0;Pooling=False'
dotnet test SQL.Workbench.slnx --collect "XPlat Code Coverage" --settings SQL.Workbench.Test/Coverage.runsettings --results-directory TestResults/coverage-localdb

$minimumCoverage = @{
    'sql-workbench' = 0.70
    'SQL.Workbench.DatabaseProviders' = 0.70
    'SQL.Workbench.QueryEditing' = 0.73
    'SQL.Workbench.Workspace' = 0.93
}
./SQL.Workbench.Test/Check-LineCoverage.ps1 -ResultsDirectory TestResults/coverage-localdb -MinimumCoverage $minimumCoverage
Remove-Item Env:SQL_WORKBENCH_SQLSERVER_CONNECTION
```

This local run does not enable the tests that require the seeded SQL Server demo or Oracle. Set the corresponding test environment variables only when those demo databases are available.

| Directory | Tests |
| --- | --- |
| `SQL.Workbench.Test/App` | WPF screens, tab commands, result grids, Excel export, and the workspace recovery dialog |
| `SQL.Workbench.Test/QueryEditing` | SQL formatting, dialect parsing, and completion behavior |
| `SQL.Workbench.Test/DatabaseProviders` | Oracle and SQL Server connections, sessions, metadata, plans, and shared query result handling |
| `SQL.Workbench.Test/Workspace` | Workspace persistence and recovery files, theme preferences, and query history |

Oracle integration tests are skipped unless enabled. Start the [local Oracle demo](../test-data/README.md) and run the DatabaseProviders project.

```powershell
$env:SQL_WORKBENCH_ORACLE_DEMO = "1"
dotnet test SQL.Workbench.Test/DatabaseProviders --collect "XPlat Code Coverage" --settings SQL.Workbench.Test/Coverage.runsettings --results-directory TestResults/DatabaseProviders
```

To verify actual plans on the disposable Oracle demo, run `docker compose -f test-data/compose.yaml exec -T oracle sqlplus -s / as sysdba` with [oracle-plan-access.sql](../test-data/oracle-plan-access.sql) as standard input. Then set `SQL_WORKBENCH_CHECK_PLAN=1`. Transaction and permission tests use disposable tables in the demo schema.

Start the [local SQL Server demo](../test-data/README.md#local-sql-server-demo) to seed sample tables and set `SQL_WORKBENCH_SQLSERVER_CONNECTION`, then run `dotnet test SQL.Workbench.Test/DatabaseProviders`. The tests verify metadata, paging, parameters, plans, and rollback.

Each CI job uploads its test results and Cobertura coverage report. The Windows tests use temporary workspaces to check tab commands, saved connection setup, result sorting and filtering, and Excel output. With the local Oracle demo enabled, they also reconnect two saved profiles, run queries, and verify each tab retains its own results. They also cover canceling recovery, closing without a recovery copy, and retrying after a workspace save fails. The Windows Oracle test also saves the filtered result through the native Excel save dialog and verifies the workbook.

To include the Windows Oracle test in the coverage report, set `SQL_WORKBENCH_ORACLE_DEMO=1` and run the solution-level `dotnet test` command above with the demo running. Reports are generated separately per test project.

## Manual WPF checks

- Switch between two connection profiles and verify each tab displays and uses its own connection.
- Cancel a running query and verify the tab can run another query.
- Open two windows, save from one window, then close the other without saving when recovery is offered.
- Export query results to Excel and open the workbook to verify values and column headers.
