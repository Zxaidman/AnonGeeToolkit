using System.IO;
using System.Diagnostics;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Schedules;
using AnonGee.Core.Text;
using AnonGee.Excel;

namespace AnonGee.Features.Essentials.ExportSchedule;

/// <summary>Default <see cref="IScheduleWorkbookExporter"/>: ClosedXML for the workbook, Excel (if present) for the finishing pass.</summary>
public sealed class ScheduleWorkbookExporter : IScheduleWorkbookExporter
{
    /// <inheritdoc />
    public Task<ScheduleExportResult> WriteAsync(string path, IReadOnlyList<ScheduleTable> tables, ScheduleExportOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(tables);
        ArgumentNullException.ThrowIfNull(options);
        return Task.Run(() =>
        {
            var sheets = tables.Select(t =>
            {
                var data = ScheduleSheetData.Prepare(t.Rows, options.StripUnits);
                return new BandedSheet(t.Name, data.Cells, data.HeaderRow) { Zebra = options.ZebraShading, ColumnWidths = data.ColumnWidths };
            });
            BandedWorkbookWriter.Write(path, sheets);

            var message = $"Exported {Plural.Of(tables.Count, "schedule")} to {Path.GetFileName(path)}";
            var (pdfSaved, info) = ExcelAutomation.Polish(path, options.SavePdf);
            if (options.SavePdf && !pdfSaved)
            {
                return new ScheduleExportResult($"{message}. PDF skipped: {info}", PdfSkipped: true);
            }

            return new ScheduleExportResult(options.SavePdf ? $"{message} and PDF" : message, PdfSkipped: false);
        });
    }

    /// <inheritdoc />
    public void Open(string path)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            FileLog.Error($"Export Schedule: could not open {path}", ex);
        }
    }
}
