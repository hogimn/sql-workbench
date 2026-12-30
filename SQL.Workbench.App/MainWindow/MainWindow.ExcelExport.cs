using System.Data;
using Microsoft.Win32;

namespace SqlWorkbench;

public partial class MainWindow
{
    private async Task ExportExcelAsync(IQueryExecutionTab editor, bool fullResult)
    {
        if (editor.Results.ActiveResult is not { } result || editor.Database.Execution.IsBusy ||
            (fullResult ? result.Cursor?.IsOpen != true : editor.Results.VisibleRows.Count == 0))
        {
            return;
        }
        var dialog = new SaveFileDialog
        {
            Filter = "Excel workbook (*.xlsx)|*.xlsx",
            DefaultExt = ".xlsx",
            FileName = "query-results.xlsx"
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        await EditorOperationRunner.RunAsync(editor, "Writing Excel workbook…", async cancellationToken =>
        {
            var columns = result.Table.Columns.Cast<DataColumn>().Select(column => column.ColumnName).ToArray();
            var rows = fullResult ? EditorResultCommands.ReadFullResultAsync(result, cancellationToken) :
                editor.Results.VisibleRows.Select(row => row.Row.ItemArray).ToAsyncEnumerable();
            long count = await Task.Run(() => ExcelResultExporter.WriteAsync(dialog.FileName, columns, rows,
                cancellationToken), cancellationToken);
            editor.Results.Feedback = fullResult
                ? $"Exported {count:N0} rows to Excel. Run the query again to reopen the result cursor."
                : $"Exported {count:N0} visible rows to Excel.";
        }, (error, cancellationToken) =>
        {
            editor.Results.Feedback = cancellationToken.IsCancellationRequested ? "Excel export canceled." : error.Message;
            if (fullResult && result.Cursor?.IsOpen == false)
            {
                editor.Results.Feedback += " Run the query again to reopen the result cursor.";
            }
        });
    }
}
