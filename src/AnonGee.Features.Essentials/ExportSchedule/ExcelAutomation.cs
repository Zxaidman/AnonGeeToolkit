using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using AnonGee.Core.Diagnostics;

namespace AnonGee.Features.Essentials.ExportSchedule;

/// <summary>
/// Optional finishing pass through Microsoft Excel (late-bound COM, no interop assembly): exact
/// column AutoFit, page setup, and the PDF export. Degrades quietly when Excel is not installed;
/// the workbook already has estimated widths and landscape, one-page-wide page setup.
/// </summary>
internal static class ExcelAutomation
{
    private const BindingFlags Get = BindingFlags.GetProperty;
    private const BindingFlags Set = BindingFlags.SetProperty;
    private const BindingFlags Call = BindingFlags.InvokeMethod;
    private const int XlLandscape = 2;
    private const int XlTypePdf = 0;

    /// <summary>Opens the saved workbook in a hidden Excel, fits columns, sets up pages, saves, and exports a PDF when asked.</summary>
    /// <returns>Whether a PDF was written, and why not when it was not.</returns>
    public static (bool PdfSaved, string Info) Polish(string xlsxPath, bool wantPdf)
    {
        var type = Type.GetTypeFromProgID("Excel.Application");
        if (type is null)
        {
            return (false, "Microsoft Excel is not installed");
        }

        object? excel = null;
        try
        {
            excel = Activator.CreateInstance(type)!;
            type.InvokeMember("Visible", Set, null, excel, [false], null);
            type.InvokeMember("DisplayAlerts", Set, null, excel, [false], null);

            var workbooks = Member(excel, "Workbooks", Get);
            var workbook = Member(workbooks, "Open", Call, xlsxPath);
            var sheets = Member(workbook, "Worksheets", Get);
            var count = Convert.ToInt32(Member(sheets, "Count", Get), System.Globalization.CultureInfo.InvariantCulture);
            for (var i = 1; i <= count; i++)
            {
                var sheet = Member(sheets, "Item", Get, i);

                // True AutoFit uses the real cell font, like double-clicking the column border.
                // Rows are deliberately not auto-fitted: that would shrink them below the minimum height.
                Member(Member(sheet, "Columns", Get), "AutoFit", Call);

                var setup = Member(sheet, "PageSetup", Get);
                Member(setup, "Orientation", Set, XlLandscape);
                Member(setup, "Zoom", Set, false);
                Member(setup, "FitToPagesWide", Set, 1);
                Member(setup, "FitToPagesTall", Set, false);
                Release(setup);
                Release(sheet);
            }

            Member(workbook, "Save", Call);
            var pdf = false;
            if (wantPdf)
            {
                Member(workbook, "ExportAsFixedFormat", Call, XlTypePdf, Path.ChangeExtension(xlsxPath, ".pdf"));
                pdf = true;
            }

            Member(workbook, "Close", Call, false);
            Release(sheets);
            Release(workbook);
            Release(workbooks);
            return (pdf, "ok");
        }
#pragma warning disable CA1031 // Excel is optional: any failure (COM, licensing, a dialog) only skips the polish.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            var inner = ex is TargetInvocationException { InnerException: { } e } ? e : ex;
            FileLog.Error("Export Schedule: Excel finishing pass failed", inner);
            return (false, inner.Message);
        }
        finally
        {
            if (excel is not null)
            {
                try
                {
                    type.InvokeMember("Quit", Call, null, excel, null, null);
                }
                catch (Exception ex) when (ex is COMException or TargetInvocationException)
                {
                    FileLog.Info($"Export Schedule: Excel did not quit cleanly: {ex.Message}");
                }

                Release(excel);
            }
        }
    }

    private static object Member(object target, string name, BindingFlags flags, params object[] args) =>
        target.GetType().InvokeMember(name, flags, null, target, args.Length == 0 ? null : args, null)!;

    private static void Release(object? com)
    {
        if (com is not null && Marshal.IsComObject(com))
        {
            Marshal.ReleaseComObject(com);
        }
    }
}
