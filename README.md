# SQL Workbench

SQL Workbench is one WPF application in a single repository.

| Directory | Responsibility |
| --- | --- |
| `SQL.Workbench.App` | WPF screens, editor integration, Windows credential storage, and Excel export |
| `SQL.Workbench.QueryEditing` | SQL formatting, parsing, and completion rules for Oracle and SQL Server |
| `SQL.Workbench.QueryContracts` | Statement and database object types and built-in provider IDs shared by editing and database access |
| `SQL.Workbench.Workspace` | Workspace snapshots, saved profiles, favorites, and execution history |
| `SQL.Workbench.DatabaseProviders` | Standalone provider API, shared execution types, Oracle and SQL Server access, plans, and provider discovery |
| `SQL.Workbench.Test/App` | WPF behavior, tab and connection flows, and Excel export |
| `SQL.Workbench.Test/QueryEditing` | SQL formatting, dialect parsing, and completion behavior |
| `SQL.Workbench.Test/DatabaseProviders` | Oracle and SQL Server connections, query execution, metadata, plans, and shared result paging |
| `SQL.Workbench.Test/Workspace` | Workspace snapshots, recovery files, and query history |

## Project references

Each arrow points from a project to a project it references.

```mermaid
flowchart LR
    App --> QueryEditing
    App --> DatabaseProviders
    App --> Workspace
    QueryEditing --> QueryContracts
    DatabaseProviders --> QueryContracts
```

The app composes the provider catalog and the SQL dialect catalog. DatabaseProviders owns the provider API, query execution, and Oracle and SQL Server database access. Its public methods use `DatabaseConnectionSettings`, which the app maps from its saved Workspace `Profile`. QueryEditing and DatabaseProviders both reference QueryContracts, which has no package dependencies. The shared types retain their original namespaces, and DatabaseProviders forwards those types to QueryContracts for existing consumers.

The provider catalog discovers concrete `IDatabaseProvider` implementations in its own assembly. The connection dialog reads provider supplied connection fields. The app resolves the matching `ISqlDialect` separately through `SqlDialectCatalog`. To add a database, implement its connection, session, metadata, and plan support in DatabaseProviders, add its dialect and parser under QueryEditing, add the driver's package reference to DatabaseProviders, and add tests for both layers. Both catalogs discover implementations in their own assemblies. Keep provider IDs stable and use the same ID in the dialect. Credentials use the shared password field and password store; provider options are stored as generic profile values.

## App folders

Feature screens and their ViewModels are grouped together. The `MainWindow` folder contains the shell view, event handlers, and composition code.

| Folder | Responsibility |
| --- | --- |
| `Appearance` | Theme resources and preferences |
| `Connections` | Saved profiles, per-tab connection state, and the connection dialog |
| `Editor` | Editor tab view, completion suggestions, and tab state |
| `Explorer` | Database object browsing and details |
| `Favorites` | Saved SQL and its window |
| `History` | Query history and its window |
| `Plans` | Estimated and actual execution plan commands and display |
| `Queries` | Query runs, bind prompts, transaction actions, and result presentation |
| `Results` | Result grid, paging, filtering, and Excel export |
| `MainWindow` | Main window XAML, keyboard shortcuts, feature wiring, and shell event handlers |
| `ViewModels` | Main window view model and its view actions |
| `Workspace` | Workspace load, save, and recovery |
| `Mvvm` | Observable view model and command base types |

## How Ctrl+Enter runs a query

1. [MainWindow.KeyboardShortcuts.cs](SQL.Workbench.App/MainWindow/MainWindow.KeyboardShortcuts.cs) forwards key events to [EditorKeyboardCoordinator.cs](SQL.Workbench.App/Editor/EditorKeyboardCoordinator.cs), which handles Ctrl+Enter for the active tab and connects its saved profile if needed.
2. [QueryRunCommands.cs](SQL.Workbench.App/Queries/QueryRunCommands.cs) prepares the SQL from the selection or caret position and prompts for any bind parameters. [EditorExecutionState.cs](SQL.Workbench.App/Connections/EditorExecutionState.cs) owns the tab's session and cancellation state.
3. [SqlExecutionService.cs](SQL.Workbench.App/Queries/SqlExecutionService.cs) calls `IQuerySession.ExecuteAsync`. The Oracle or SQL Server session sends the command to the database and returns a result. [QueryResultsPane.xaml.cs](SQL.Workbench.App/Results/QueryResultsPane.xaml.cs) displays the rows and exposes paging when a cursor is available.

F7 uses [ExecutionPlanCommands.cs](SQL.Workbench.App/Plans/ExecutionPlanCommands.cs) to request an estimated plan. `ExecutionPlanViewModel` and `ExecutionPlanWindow` display it.

## Using the workbench

Choose **Oracle** or **SQL Server** when adding a connection. SQL Server supports SQL username and password, T-SQL formatting and completion, `@parameter` prompts, `GO` batches, table and view browsing, columns, constraints and indexes, result paging, and commit and rollback. For each SQL Server command, the grid displays the initial result set if it has columns.

With the SQL editor focused, use **F7** for an estimated execution plan. Use **Run with stats** or **Ctrl+Shift+Enter** for an actual execution plan on either database. SQL Server plan commands accept one SELECT query without INTO. Estimated plans require a query without external parameters, and SQL Server requires SHOWPLAN permission on the referenced databases.

Both providers suggest columns for table aliases and common table expressions and can suggest join predicates from foreign keys.

The grid holds up to 10,000 fetched rows per result. **Export Excel** saves the visible rows in the current sort order. When the result has an open cursor, **Export full result** writes the already fetched rows and the remaining cursor pages in query order, ignoring the grid filter and sort. It uses up the open cursor. To fetch more rows in the grid after exporting, run the query again.

**Run with stats** collects statistics for the full query and shows up to 10,000 rows. Run the query without statistics to export a larger result.

Workspace files without a `schemaVersion` are migrated when read and saved with version 1. A damaged workspace or an unsupported version can be preserved while saving the current session as a separate recovery copy.

Build and run from the repository root with the Windows .NET 10 SDK.

```powershell
dotnet build SQL.Workbench.slnx
dotnet run --project SQL.Workbench.App
```

See the [local database fixtures](test-data/README.md) and [regression check commands](SQL.Workbench.Test/README.md).
