using System.Globalization;
using AnonGee.Core.Reports;

namespace AnonGee.Excel;

/// <summary>
/// Writes a <see cref="ReportDocument"/> to .xlsx: a Summary sheet with the headline facts,
/// then one sheet per table, all in the <see cref="WorkbookWriter"/> house style (bold header,
/// frozen, filtered, fitted). The same report also goes to HTML through
/// <see cref="HtmlReportWriter"/>, so a tool builds its report once.
/// </summary>
public static class ReportWorkbookWriter
{
    /// <summary>Name of the first sheet.</summary>
    public const string SummarySheetName = "Summary";

    /// <summary>Writes <paramref name="report"/> to <paramref name="path"/>, replacing any existing file.</summary>
    /// <exception cref="IOException">The file is open in Excel or the folder is not writable.</exception>
    public static void Write(string path, ReportDocument report)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        WorkbookWriter.Write(path, ToSheets(report));
    }

    /// <summary>The sheets <see cref="Write"/> writes: Summary first, then every table in order.</summary>
    public static IReadOnlyList<SheetTable> ToSheets(ReportDocument report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var title = $"{report.Title} · {report.Subtitle} · read {report.GeneratedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}";
        var summary = new SheetTable(
            SummarySheetName,
            ["Measure", "Value", "Status", "Note"],
            report.Facts.Select(f => (IReadOnlyList<object?>)[f.Label, f.Value, f.Status == ReportStatus.None ? null : f.Status.ToString(), f.Note]).ToList())
        {
            Title = title,
            AutoFilter = false,
        };

        var sheets = new List<SheetTable>(report.Tables.Count + 1) { summary };
        sheets.AddRange(report.Tables.Select(ToSheetTable));
        return sheets;
    }

    /// <summary>One report table as a sheet, its name as the sheet title.</summary>
    public static SheetTable ToSheetTable(this ReportTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        return new SheetTable(table.Name, table.Headers, table.Rows) { Title = table.Description ?? table.Name };
    }
}
