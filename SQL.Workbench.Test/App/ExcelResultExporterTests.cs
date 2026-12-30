using System.Data;
using System.IO;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using SqlWorkbench;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed class ExcelResultExporterTests
{
    private static readonly string[] ExpectedExcelHeaders = ["ID", "LABEL", "OPTIONAL"];

    [Fact]
    public async Task CanceledStreamingExportPreservesAnExistingWorkbook()
    {
        var directory = Directory.CreateTempSubdirectory("SqlWorkbench.ExcelCancel.");
        using var cancellation = new CancellationTokenSource();
        string path = Path.Combine(directory.FullName, "results.xlsx");
        try
        {
            await File.WriteAllTextAsync(path, "existing file");
            var rows = new[] { 1, 2 }.Select<int, object?[]>(value =>
            {
                if (value == 2)
                {
                    cancellation.Cancel();
                }
                return [value];
            }).ToAsyncEnumerable();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                ExcelResultExporter.WriteAsync(path, ["ID"], rows, cancellation.Token));

            Assert.Equal("existing file", await File.ReadAllTextAsync(path));
            Assert.Single(directory.GetFiles());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ExcelExportPreservesHeadersAndCellTypes()
    {
        string directory = Directory.CreateTempSubdirectory("SqlWorkbench.Excel.").FullName;
        try
        {
            string path = Path.Combine(directory, "results.xlsx");
            using var data = new DataTable();
            data.Columns.Add("ID", typeof(int));
            data.Columns.Add("LABEL", typeof(string));
            data.Columns.Add("OPTIONAL", typeof(string));
            data.Rows.Add(42, "=SUM(A1:A5)", DBNull.Value);

            long count = await ExcelResultExporter.WriteAsync(path, ExpectedExcelHeaders,
                data.Rows.Cast<DataRow>().Select(row => row.ItemArray).ToAsyncEnumerable(), CancellationToken.None);
            Assert.Equal(1, count);

            using var workbook = SpreadsheetDocument.Open(path, false);
            var sheet = Assert.Single(workbook.WorkbookPart!.WorksheetParts);
            var rows = sheet.Worksheet!.Descendants<Row>().ToArray();
            Assert.Equal(2, rows.Length);
            Assert.Equal(ExpectedExcelHeaders, rows[0].Elements<Cell>().Select(cell => cell.InnerText));
            Assert.Collection(rows[1].Elements<Cell>(),
                cell =>
                {
                    Assert.Equal(CellValues.Number, cell.DataType?.Value ?? CellValues.Number);
                    Assert.Equal("42", cell.InnerText);
                },
                cell =>
                {
                    Assert.Equal(CellValues.InlineString, cell.DataType?.Value);
                    Assert.Null(cell.CellFormula);
                    Assert.Equal("=SUM(A1:A5)", cell.InnerText);
                },
                cell => Assert.Empty(cell.InnerText));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
