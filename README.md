# SQL Workbench

[![MIT License](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4.svg)](#getting-started)
[![Windows desktop](https://img.shields.io/badge/Platform-Windows-0078D4.svg)](#getting-started)
[![Tests](https://github.com/hogimn/sql-workbench/actions/workflows/tests.yml/badge.svg?branch=main)](https://github.com/hogimn/sql-workbench/actions/workflows/tests.yml)

<img src="docs/app-icon.png" alt="SQL Workbench app icon" width="96" height="96">

SQL Workbench is a Windows desktop SQL client. Use it to browse a database schema, write and run queries across editor tabs, inspect execution plans, and export results to Excel. Each tab can use its own connection profile, so you can work across databases in one window.

**Supported databases** — Oracle and Microsoft SQL Server.

![SQL Workbench showing the database explorer, tabbed SQL editor, and department summary result grid](docs/screenshots/query-workspace.png)

The app's query workspace showing a demo connection, sample schema objects, and example query results.

## What you can do

- **Browse schemas.** Find tables and views, preview data, and inspect columns, constraints, and indexes.
- **Write and run SQL.** Open and save SQL scripts, format statements for your database, and use schema-aware completion for columns and foreign-key joins. Run a selection or the statement at the cursor with **Ctrl+Enter**, or run the editor as a script with **Alt+X**.
- **Review results and plans.** Sort and filter the result grid, fetch additional rows, and export to Excel. Inspect an estimated plan or run a query with statistics to see its actual plan.
- **Manage sessions and saved work.** Save connection profiles and favorite statements, revisit query history, and resume editor tabs from the saved workspace. Use **Commit** or **Rollback** on the tab that made the changes.

## Install on Windows

Download the Windows x64 `Setup.exe` from the [latest release](https://github.com/hogimn/sql-workbench/releases/latest) and run it. The installer includes the .NET runtime. SQL Workbench checks for updates when it starts, downloads them in the background, and applies them the next time you open the app.

## Getting started

Build and run from the repository root with the Windows .NET 10 SDK.

```powershell
dotnet build SQL.Workbench.slnx
dotnet run --project SQL.Workbench.App
```

Open **Manage connections…** to add a connection profile, then select it from **Tab connection** in a SQL tab. The [local database fixtures](test-data/README.md) provide sample data for trying the app locally.

## Using the workbench

Press **F1** or choose **Workspace → Keyboard shortcuts** to open the searchable shortcut list. Press **Esc** to close it.

To change a shortcut, select its row in the shortcut list, press **F2** and enter the new key combination. **Esc** cancels the current cell edit. Choose **Save** to apply the changes to the workspace. Vim motions, pane navigation and the **F1** help key are fixed. The tables below show the defaults.

With the SQL editor focused, use **F7** for an estimated execution plan. Use **Run with stats** or **Ctrl+Shift+Enter** for an actual execution plan. Plan commands can require database-specific permissions and have restrictions on eligible statements.

SQL completion suggests columns for table aliases and common table expressions and can suggest join predicates from foreign keys.

Turn on **Diff mode** in the result grid to highlight cells whose values differ from the visible row below. Choose **Row above** to change the comparison direction in both grids. Comparisons follow the current sort and filter order. **Changed columns only** keeps the first column for context and hides columns with no differences. Clear it to see all columns.

The comparison grid shows changed columns side by side for the selected row and the visible row below it. Choose **Row above** to compare in the other direction. Filter by column name or value, sort by clicking a column header, and copy cells or export the visible comparison to Excel. In Vim mode, use **Ctrl+W**, then **J**, **↓**, **L**, or **→** from the result grid to enter the comparison. Both grids support the Vim keys below. Press **Ctrl+W** followed by **K**, **↑**, **H**, or **←** to return to the results.

In Vim Normal mode, press **Ctrl+W**, then **J** or **↓** to focus the result grid. Press **Ctrl+W**, then **K** or **↑** to return to the editor. The editor and grid remember the caret and current cell when you switch between them.

| Grid keys | Action |
| --- | --- |
| `h/j/k/l`, arrow keys | Move between visible cells. Use a count such as `3j` to repeat the motion. |
| `w/e`, `b` | Move forward or backward across cells, wrapping at row boundaries. |
| `0`, `^`, `$` | Move to the first, first nonblank, or last cell in the row. |
| `gg`, `G`, `10G`, `50%` | Jump to the first row, last row, a numbered row, or a percentage of the result. |
| `Ctrl+F/B`, `Ctrl+D/U` | Move a full or half page down or up. |
| `/`, `?`, `n/N` | Find a cell forward or backward, then repeat in the same or opposite direction. |
| `f/F`, `t/T` | Type a character to jump to a matching cell in the same row, or stop one cell short. |
| `Ctrl+O/I` | Go back or forward through result jumps. |

With either grid focused, use **Ctrl+plus** or **Ctrl+minus** to change the font size of both grids. The workspace saves the grid font size separately from the editor font size.

| Result area shortcut | Action |
| --- | --- |
| `Ctrl+Shift+D` | Toggle Diff mode. |
| `Ctrl+Shift+R` | Switch between the row below and the row above. |
| `Ctrl+Shift+C` | Toggle **Changed columns only**. |
| `Ctrl+Shift+O` | Sort by the current column. Repeat to reverse the sort. |
| `Ctrl+Shift+F` | Focus the grid's filter. Press **Enter** or **Esc** to return to the grid. |
| `Ctrl+Shift+A` | Fetch all rows from the current result. |
| `Ctrl+Shift+E` | Export the current grid to Excel. |

Results load one page at a time. Use **Fetch next 200** to load another page or **Fetch all rows** to load the rest into the grid. **Export Excel** saves the fetched rows that match the current filter, in the current sort order. To export every row, fetch all rows and clear the filter before exporting.

**Run with stats** collects execution statistics and loads the full result into the grid.

Workspace files without a `schemaVersion` are migrated when read and saved with version 1. A damaged workspace or an unsupported version can be preserved while saving the current session as a separate recovery copy.

## Repository structure

| Directory | Responsibility |
| --- | --- |
| `SQL.Workbench.App` | WPF screens, editor integration, Windows credential storage, and Excel export |
| `SQL.Workbench.QueryEditing` | SQL formatting, parsing, and completion rules by SQL dialect |
| `SQL.Workbench.QueryContracts` | Statement and database object types and built-in provider IDs shared by editing and database access |
| `SQL.Workbench.Workspace` | Workspace snapshots, saved profiles, favorites, and execution history |
| `SQL.Workbench.DatabaseProviders` | Standalone provider API, shared execution types, database access, plans, and provider discovery |
| `SQL.Workbench.Test/App` | WPF behavior, tab and connection flows, and Excel export |
| `SQL.Workbench.Test/QueryEditing` | SQL formatting, dialect parsing, and completion behavior |
| `SQL.Workbench.Test/DatabaseProviders` | database connections, query execution, metadata, plans, and shared result paging |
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

The app composes the provider catalog and the SQL dialect catalog. DatabaseProviders owns the provider API, query execution, and database access. Its public methods use `DatabaseConnectionSettings`, which the app maps from its saved Workspace `Profile`. QueryEditing and DatabaseProviders both reference QueryContracts, which has no package dependencies. The shared types retain their original namespaces, and DatabaseProviders forwards those types to QueryContracts for existing consumers.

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
3. [SqlExecutionService.cs](SQL.Workbench.App/Queries/SqlExecutionService.cs) calls `IQuerySession.ExecuteAsync`. The provider session sends the command to the database and returns a result. [QueryResultsPane.xaml.cs](SQL.Workbench.App/Results/QueryResultsPane.xaml.cs) displays the rows and exposes paging when a cursor is available.

F7 uses [ExecutionPlanCommands.cs](SQL.Workbench.App/Plans/ExecutionPlanCommands.cs) to request an estimated plan. `ExecutionPlanViewModel` and `ExecutionPlanWindow` display it.

See the [regression check commands](SQL.Workbench.Test/README.md).

## Publish a release

Set `Version` in `SQL.Workbench.App/SQL.Workbench.App.csproj`, commit the version change, and push a matching tag such as `1.0.1`. The [release workflow](.github/workflows/release.yml) creates a GitHub release draft with the installer, full update package, and update feed. Test the installer and publish the draft with all three files attached. Installed copies can detect the new version once the release is public.
