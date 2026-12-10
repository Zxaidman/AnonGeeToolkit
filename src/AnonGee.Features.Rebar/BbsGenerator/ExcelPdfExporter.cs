using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using AnonGee.Core.Diagnostics;

namespace AnonGee.Features.Rebar.BbsGenerator;

/// <summary>Result of a PDF export.</summary>
/// <param name="Succeeded">True when the PDF was written.</param>
/// <param name="Message">What happened, for the export log.</param>
/// <param name="PdfPath">The PDF, when written.</param>
public sealed record PdfExportResult(bool Succeeded, string Message, string? PdfPath);

/// <summary>
/// Turns a workbook into a PDF with the user's own Microsoft Excel, driven late-bound through COM
/// (no interop assembly, no extra package). Without Excel the export says so and the workbook stays.
/// </summary>
/// <remarks>
/// The pyRevit tool fell back to fpdf2 when Excel was missing; that fallback is not ported (it
/// needs a PDF library this add-in does not ship). Excel runs on its own STA thread so Revit's
/// UI thread never waits on it.
/// </remarks>
public static class ExcelPdfExporter
{
    private const int XlTypePdf = 0;

    /// <summary>Exports <paramref name="workbookPath"/> to a PDF beside it (same name, .pdf).</summary>
    public static Task<PdfExportResult> ExportAsync(string workbookPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workbookPath);
        var pdfPath = Path.ChangeExtension(workbookPath, ".pdf");
        var done = new TaskCompletionSource<PdfExportResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => done.SetResult(Export(workbookPath, pdfPath))) { IsBackground = true, Name = "AnonGee PDF export" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    private static PdfExportResult Export(string workbookPath, string pdfPath)
    {
        if (!File.Exists(workbookPath))
        {
            return new PdfExportResult(false, $"Excel file not found: {workbookPath}", null);
        }

        var excelType = Type.GetTypeFromProgID("Excel.Application");
        if (excelType is null)
        {
            return new PdfExportResult(false, "Microsoft Excel is not installed, so no PDF was made. The Excel workbook was saved; print it to PDF from any spreadsheet program.", null);
        }

        object? excel = null;
        object? workbooks = null;
        object? workbook = null;
        try
        {
            excel = Activator.CreateInstance(excelType)
                ?? throw new InvalidOperationException("Excel could not be started.");
            Set(excel, "Visible", false);
            Set(excel, "DisplayAlerts", false);
            workbooks = Get(excel, "Workbooks");
            workbook = Call(workbooks!, "Open", workbookPath);
            Call(workbook!, "ExportAsFixedFormat", XlTypePdf, pdfPath);
            return new PdfExportResult(true, $"PDF saved via Excel: {pdfPath}", pdfPath);
        }
#pragma warning disable CA1031 // Any COM failure becomes a message in the export log; the workbook is already saved.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            var reason = ex is TargetInvocationException { InnerException: { } inner } ? inner.Message : ex.Message;
            FileLog.Error("BBS Generator: PDF export failed", ex);
            return new PdfExportResult(false, $"PDF export failed: {reason}", null);
        }
        finally
        {
            Close(workbook, excel);
            Release(workbook);
            Release(workbooks);
            Release(excel);
        }
    }

    private static void Close(object? workbook, object? excel)
    {
        try
        {
            if (workbook is not null)
            {
                Call(workbook, "Close", false);
            }

            if (excel is not null)
            {
                Call(excel, "Quit");
            }
        }
        catch (Exception ex) when (ex is TargetInvocationException or COMException)
        {
            FileLog.Error("BBS Generator: closing Excel failed", ex);
        }
    }

    private static object? Get(object target, string name) =>
        target.GetType().InvokeMember(name, BindingFlags.GetProperty, null, target, null, System.Globalization.CultureInfo.InvariantCulture);

    private static void Set(object target, string name, object value) =>
        target.GetType().InvokeMember(name, BindingFlags.SetProperty, null, target, [value], System.Globalization.CultureInfo.InvariantCulture);

    private static object? Call(object target, string name, params object[] args) =>
        target.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, target, args, System.Globalization.CultureInfo.InvariantCulture);

    private static void Release(object? comObject)
    {
        if (comObject is not null && OperatingSystem.IsWindows() && Marshal.IsComObject(comObject))
        {
            Marshal.FinalReleaseComObject(comObject);
        }
    }
}
