using System.Diagnostics;
using System.IO;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Reports;
using AnonGee.Excel;

namespace AnonGee.Features.ModelHealth.Health;

/// <summary>Saves a report as Excel or HTML, chosen by the file's extension, and opens it.</summary>
public interface IReportExporter
{
    /// <summary>The save-dialog filter: Excel first, then HTML.</summary>
    string Filter { get; }

    /// <summary>Writes <paramref name="report"/> to <paramref name="path"/> (.xlsx or .html/.htm).</summary>
    /// <exception cref="NotSupportedException">Any other extension.</exception>
    /// <exception cref="System.IO.IOException">The file is open elsewhere or the folder is not writable.</exception>
    Task WriteAsync(string path, ReportDocument report);

    /// <summary>Opens the file in its default program; a failure is logged, never thrown.</summary>
    void Open(string path);
}

/// <summary>Default <see cref="IReportExporter"/>: <see cref="ReportWorkbookWriter"/> and <see cref="HtmlReportWriter"/>.</summary>
public sealed class ReportExporter : IReportExporter
{
    /// <inheritdoc />
    public string Filter => "Excel workbook (*.xlsx)|*.xlsx|HTML report (*.html)|*.html";

    /// <inheritdoc />
    public Task WriteAsync(string path, ReportDocument report)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(report);
        var write = FormatOf(path) switch
        {
            ReportFormat.Excel => (Action)(() => ReportWorkbookWriter.Write(path, report)),
            ReportFormat.Html => () => HtmlReportWriter.Write(path, report),
            _ => throw new NotSupportedException($"Save the report as .xlsx or .html, not {Path.GetExtension(path)}."),
        };

        // Off the UI thread: a large workbook takes a moment and the window should stay responsive.
        return Task.Run(write);
    }

    /// <inheritdoc />
    public void Open(string path)
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
#pragma warning disable CA1031 // Opening is a convenience; the file is saved either way.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"Could not open {path}", ex);
        }
    }

    /// <summary>The format a path's extension asks for.</summary>
    public static ReportFormat FormatOf(string path) => Path.GetExtension(path ?? string.Empty).ToUpperInvariant() switch
    {
        ".XLSX" => ReportFormat.Excel,
        ".HTML" or ".HTM" => ReportFormat.Html,
        _ => ReportFormat.Unknown,
    };
}

/// <summary>Report file formats.</summary>
public enum ReportFormat
{
    /// <summary>Not a report format.</summary>
    Unknown,

    /// <summary>.xlsx workbook.</summary>
    Excel,

    /// <summary>Self-contained .html page.</summary>
    Html,
}
