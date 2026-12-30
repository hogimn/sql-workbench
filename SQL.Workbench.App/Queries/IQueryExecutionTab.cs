using SqlWorkbench.Connections;
using SqlWorkbench.Results;

namespace SqlWorkbench.Queries;

internal interface IQueryExecutionTab
{
    TabConnectionState Database { get; }
    string Name { get; }
    string SqlText { get; }
    int CaretOffset { get; }
    string SelectedText { get; }
    IQueryResultDisplay Results { get; }
}
