namespace AnonGee.Features.Essentials.ExportSchedule;

/// <summary>The options the window offers.</summary>
/// <param name="StripUnits">Turn "1,250 mm" into the number 1250.</param>
/// <param name="ZebraShading">Shade every other body row.</param>
/// <param name="SavePdf">Also save a PDF next to the workbook (needs Microsoft Excel).</param>
public sealed record ScheduleExportOptions(bool StripUnits, bool ZebraShading, bool SavePdf);

/// <summary>What the export produced.</summary>
/// <param name="Message">The line for the status badge.</param>
/// <param name="PdfSkipped">True when a PDF was asked for but could not be made.</param>
public sealed record ScheduleExportResult(string Message, bool PdfSkipped);

/// <summary>Writes exported schedules to an .xlsx (and optionally a PDF), and opens the result.</summary>
public interface IScheduleWorkbookExporter
{
    /// <summary>Writes <paramref name="tables"/> to <paramref name="path"/>, one sheet each. Runs off the UI thread.</summary>
    Task<ScheduleExportResult> WriteAsync(string path, IReadOnlyList<ScheduleTable> tables, ScheduleExportOptions options);

    /// <summary>Opens <paramref name="path"/> in its default program. Never throws: a failure is logged.</summary>
    void Open(string path);
}
