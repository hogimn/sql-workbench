using System.Data;

namespace SqlWorkbench;

public partial class MainWindow
{
    private async Task ExportExcelAsync(IQueryExecutionTab editor)
    {
        if (editor.Results.ActiveResult is not { } result || editor.Database.Execution.IsBusy ||
            editor.Results.VisibleRows.Count == 0)
        {
            return;
        }
        var dialog = ExcelResultExporter.CreateSaveDialog("query-results.xlsx");
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        await EditorOperationRunner.RunAsync(editor, "Writing Excel workbook…", async cancellationToken =>
        {
            var columns = result.Table.Columns.Cast<DataColumn>().Select(column => column.ColumnName).ToArray();
            var rows = editor.Results.VisibleRows.Select(row => row.Row.ItemArray).ToAsyncEnumerable();
            long count = await Task.Run(() => ExcelResultExporter.WriteAsync(dialog.FileName, columns, rows,
                cancellationToken), cancellationToken);
            editor.Results.Feedback = $"Exported {count:N0} visible rows to Excel.";
        }, (error, cancellationToken) =>
        {
            editor.Results.Feedback = cancellationToken.IsCancellationRequested ? "Excel export canceled." : error.Message;
        });
    }
}
