using System.Data;
using SqlWorkbench.DatabaseProviders.QueryExecution.Queries;

namespace SqlWorkbench.Results;

internal interface IQueryResultDisplay
{
    DataTable? Table { get; }
    QueryResultsViewModel.DisplayedResult? ActiveResult { get; }
    IReadOnlyList<DataRowView> VisibleRows { get; }
    string ScriptResultSummary { get; }
    bool IsConnected { get; set; }
    string Feedback { get; set; }
    void Clear();
    void ShowQueryResult(QueryResult query, string sql);
    void AddScriptResult(int statement, QueryResult query, string sql);
    void AppendFetchedRows(QueryResultsViewModel.DisplayedResult target, QueryResult query, bool refresh = true);
    void RefreshDisplayedRows(QueryResultsViewModel.DisplayedResult target);
}
