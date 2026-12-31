using System.Globalization;
using System.IO;
using System.IO.Packaging;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.Win32;

namespace SqlWorkbench;

internal static partial class ExcelResultExporter
{
    public static SaveFileDialog CreateSaveDialog(string fileName) => new()
    {
        Filter = "Excel workbook (*.xlsx)|*.xlsx",
        DefaultExt = ".xlsx",
        FileName = fileName
    };

    private const int MaxWorksheetRows = 1_048_576;
    private const int MaxWorksheetColumns = 16_384;
    private const int MaxCellTextLength = 32_767;
    private const uint DateFormatId = 164;
    private const uint DateStyleIndex = 1;
    private const string SpreadsheetContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.";
    private const string RelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";

    public static async Task<long> WriteAsync(string path, IReadOnlyList<string> columns,
        IAsyncEnumerable<object?[]> rows, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (columns.Count > MaxWorksheetColumns)
        {
            throw new InvalidOperationException($"Excel supports up to {MaxWorksheetColumns:N0} columns per sheet.");
        }

        string temporary = Path.Combine(Path.GetDirectoryName(path)!, $".sql-workbench-{Guid.NewGuid():N}.tmp");
        long written = 0;
        try
        {
            // A write-only package streams ZIP entries directly. Open each part once, in creation order.
            using (var package = Package.Open(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                var sheets = new Sheets();
                const int dataRowsPerSheet = MaxWorksheetRows - 1;
                await using var source = rows.GetAsyncEnumerator(cancellationToken);
                bool hasRow = await source.MoveNextAsync().ConfigureAwait(false);
                for (int sheetNumber = 1; hasRow || sheetNumber == 1; sheetNumber++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string sheetPath = $"worksheets/sheet{sheetNumber}.xml";
                    var sheetPart = package.CreatePart(PartUri("/xl/" + sheetPath), SpreadsheetContentType + "worksheet+xml",
                        CompressionOption.Normal);
                    sheets.Append(new Sheet
                    {
                        Id = $"sheet{sheetNumber}",
                        SheetId = (uint)sheetNumber,
                        Name = sheetNumber == 1 ? "Results" : $"Results {sheetNumber}"
                    });
                    using var sheetStream = sheetPart.GetStream(FileMode.Create, FileAccess.Write);
                    using var writer = OpenXmlWriter.Create(sheetStream);
                    writer.WriteStartElement(new Worksheet());
                    writer.WriteStartElement(new SheetData());
                    writer.WriteStartElement(new Row());
                    foreach (string column in columns)
                    {
                        writer.WriteElement(TextCell(column));
                    }
                    writer.WriteEndElement();
                    for (int index = 0; index < dataRowsPerSheet && hasRow; index++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        writer.WriteStartElement(new Row());
                        foreach (object? value in source.Current)
                        {
                            writer.WriteElement(ToCell(value));
                        }
                        writer.WriteEndElement();
                        written++;
                        hasRow = await source.MoveNextAsync().ConfigureAwait(false);
                    }
                    writer.WriteEndElement();
                    writer.WriteEndElement();
                }
                WriteWorkbook(package, sheets);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, path, true);
            return written;
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    private static Cell ToCell(object? value)
    {
        switch (value)
        {
            case null or DBNull:
                return new Cell();
            case bool boolean:
                return new Cell { DataType = CellValues.Boolean, CellValue = new CellValue(boolean ? "1" : "0") };
            case DateTime date when date >= new DateTime(1900, 3, 1):
                return new Cell { StyleIndex = DateStyleIndex, CellValue = new CellValue(date.ToOADate()) };
            case DateTime date:
                return TextCell(date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            case byte[] binary:
                return TextCell(Convert.ToHexString(binary));
        }

        string text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        if (value is byte or sbyte or short or ushort or int or uint or long or ulong or decimal ||
            value is float single && float.IsFinite(single) || value is double number && double.IsFinite(number))
        {
            string significantDigits = text.Split('E', 'e')[0].TrimStart('-', '+').Replace(".", "").Trim('0');
            const int excelNumericPrecision = 15;
            if (significantDigits.Length <= excelNumericPrecision)
            {
                return new Cell { CellValue = new CellValue(text) };
            }
        }
        return TextCell(text);
    }

    [GeneratedRegex(@"_x[0-9a-fA-F]{4}_|[\x00-\x08\x0B\x0C\x0E-\x1F\uFFFE\uFFFF]")]
    private static partial Regex SpreadsheetEscapes();

    private static Cell TextCell(string text)
    {
        if (text.Length > MaxCellTextLength)
        {
            throw new InvalidOperationException($"A value exceeds Excel’s {MaxCellTextLength:N0}-character cell limit.");
        }
        string escaped = SpreadsheetEscapes().Replace(text, match => match.Length == 1
            ? $"_x{(int)match.Value[0]:X4}_"
            : "_x005F_" + match.Value[1..]);
        return new Cell(new InlineString(new Text(escaped) { Space = SpaceProcessingModeValues.Preserve }))
        {
            DataType = CellValues.InlineString
        };
    }

    private static Uri PartUri(string path) => PackUriHelper.CreatePartUri(new Uri(path, UriKind.Relative));

    private static void WriteWorkbook(Package package, Sheets sheets)
    {
        var workbookUri = PartUri("/xl/workbook.xml");
        var part = package.CreatePart(workbookUri, SpreadsheetContentType + "sheet.main+xml", CompressionOption.Normal);
        using (var stream = part.GetStream(FileMode.Create, FileAccess.Write))
        {
            new Workbook(sheets).Save(stream);
        }
        package.CreateRelationship(workbookUri, TargetMode.Internal, RelationshipType + "officeDocument");
        foreach (var sheet in sheets.Elements<Sheet>())
        {
            part.CreateRelationship(new Uri($"worksheets/sheet{sheet.SheetId}.xml", UriKind.Relative),
                TargetMode.Internal, RelationshipType + "worksheet", sheet.Id!);
        }
        AddDateStyle(package, part);
    }

    private static void AddDateStyle(Package package, PackagePart workbook)
    {
        var part = package.CreatePart(PartUri("/xl/styles.xml"), SpreadsheetContentType + "styles+xml", CompressionOption.Normal);
        workbook.CreateRelationship(new Uri("styles.xml", UriKind.Relative), TargetMode.Internal, RelationshipType + "styles");
        var stylesheet = new Stylesheet(
            new NumberingFormats(new NumberingFormat { NumberFormatId = DateFormatId, FormatCode = "yyyy-mm-dd hh:mm:ss" }),
            new Fonts(new Font()),
            new Fills(new Fill(new PatternFill { PatternType = PatternValues.None }),
                new Fill(new PatternFill { PatternType = PatternValues.Gray125 })),
            new Borders(new Border()),
            new CellStyleFormats(new CellFormat()),
            new CellFormats(new CellFormat(), new CellFormat { NumberFormatId = DateFormatId, ApplyNumberFormat = true }),
            new CellStyles(new CellStyle { Name = "Normal", FormatId = 0, BuiltinId = 0 }));
        using var stream = part.GetStream(FileMode.Create, FileAccess.Write);
        stylesheet.Save(stream);
    }
}
