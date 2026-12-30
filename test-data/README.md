# Local Oracle demo

From the repository root, start the database with:

```sh
docker compose -f test-data/compose.yaml up -d --wait
```

Open **Manage connections…** in SQL Workbench and use the following local test profile.

| Field | Value |
| --- | --- |
| Name | Local Oracle demo |
| Host | `127.0.0.1` |
| Port | `15219` |
| Service | `FREEPDB1` |
| User | `WORKBENCH_DEMO` |
| Password | `WorkbenchDemo123` |

The fixture uses a disposable demo account and Docker binds the port to loopback.

To test TNS, select **TNS alias**, click **Choose file…**, and open the sample `tnsnames.ora`. Pick any of the five aliases from the list. They all use the same local database, user, and password. [Sample tnsnames.ora](tnsnames.ora)

- Query `DEPARTMENT_SUMMARY` for three departments, employee counts, and average salaries.
- Open **Details…** for `EMPLOYEES` to inspect columns, a foreign key, and a composite index.
- Open an editor with `SELECT * FROM employees WHERE employee_id = 1;` and press **F7** to inspect the estimated Oracle plan, then select the index step to see its access predicate.
- Use **Run with stats** on a single SELECT to fetch all rows into the result grid and see the actual plan and row statistics for the completed execution. This requires read access to `V$SESSION`, `V$SQL`, `V$SQL_PLAN`, and `V$SQL_PLAN_STATISTICS_ALL`.
- Open **History…** to filter this session’s executions and reopen a statement in a new editor tab.
- Query `ACTIVITY_LOG` for 1,205 events and test the app's 200-row first page, filtering and export. Run `SELECT * FROM activity_log ORDER BY event_id;` and click **Fetch all rows** to show all 1,205 rows, or **Fetch next 200** to load one page at a time. **Export Excel…** saves the rows currently visible after filtering and sorting. The preview uses the same client result limit without rewriting the SQL.
- In `SELECT e.fu FROM employees e;`, place the caret after `fu` and press **Ctrl+Space** to complete the column name from Oracle metadata. Try completion after `JOIN departments d ON ` to insert the foreign-key predicate.
- Run `SELECT * FROM employees WHERE employee_id = :employee_id;` and bind the number `1`.
- Put two SELECT statements in one tab and press **Alt+X** to run them in order, then switch between the result tabs. Each tab remembers its filter and sort.
- On the same SQL tab, run `UPDATE edit_sandbox SET item_status = 'REVIEW' WHERE item_id = 1;`. Query that row from a different tab, then use **Rollback** or **Commit** on the update tab and query again.

Use `docker compose -f test-data/compose.yaml stop` to stop the demo and preserve its data.

## Local SQL Server demo

In PowerShell, start the demo and seed its sample rows:

```powershell
.\test-data\start-sql-server-demo.ps1
dotnet run --project SQL.Workbench.App
```

The script reuses SQL Server on `127.0.0.1:14339` when it is already running. Otherwise, it starts the Docker Developer image. Before the first Docker start, review the [Microsoft SQL Server container instructions](https://learn.microsoft.com/sql/linux/quickstart-install-connect-docker) and accept the license by setting `$env:SQL_WORKBENCH_SQLSERVER_ACCEPT_EULA = 'Y'`.

Add this connection in SQL Workbench:

| Field | Value |
| --- | --- |
| Provider | SQL Server |
| Host | `127.0.0.1` |
| Port | `14339` |
| Database | `workbench_demo` |
| User | `sa` |
| Password | `WorkbenchDemo123!` |
| Trust server certificate | Enabled for this local fixture |

The script creates `workbench_demo` with a `workbench_demo` schema. Choose that schema in the explorer to try column and foreign-key completion, object details, and query execution. The sample data mirrors the Oracle demo, including 1,205 activity rows and an editable transaction sandbox. Try:

```sql
SELECT * FROM workbench_demo.department_summary;
SELECT * FROM workbench_demo.activity_log ORDER BY event_id;
UPDATE workbench_demo.edit_sandbox SET item_status = N'REVIEW' WHERE item_id = 1;
```

The connection string is also set in the PowerShell session for integration tests. To run them, use `dotnet test SQL.Workbench.Test/DatabaseProviders`.

If the script started the Docker container, stop it with `docker compose -f test-data/compose.sql-server.yaml stop`.
