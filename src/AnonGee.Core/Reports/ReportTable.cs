namespace AnonGee.Core.Reports;

/// <summary>
/// One table of a report: a name, column headers and value rows. Written to HTML by
/// <see cref="HtmlReportWriter"/> and to Excel by <c>AnonGee.Excel.ReportWorkbookWriter</c>,
/// so a tool builds its report once and offers both formats.
/// </summary>
/// <param name="Name">Table title; also the Excel sheet name (cleaned there).</param>
/// <param name="Headers">Column titles.</param>
/// <param name="Rows">Values, one list per row. Numbers stay numbers (right-aligned, summable in Excel); null is an empty cell.</param>
public sealed record ReportTable(string Name, IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<object?>> Rows)
{
    /// <summary>One sentence under the title saying what the table shows, or null.</summary>
    public string? Description { get; init; }

    /// <summary>Text shown instead of an empty table, for example "No warnings.".</summary>
    public string EmptyText { get; init; } = "Nothing to report.";
}

/// <summary>One headline figure of a report, shown as a tile in HTML and a row of the Summary sheet in Excel.</summary>
/// <param name="Label">What it measures ("Warnings").</param>
/// <param name="Value">The figure as shown ("1,204").</param>
/// <param name="Status">Optional colour cue.</param>
/// <param name="Note">Optional short explanation ("Aim for under 100").</param>
public sealed record ReportFact(string Label, string Value, ReportStatus Status = ReportStatus.None, string? Note = null);

/// <summary>Colour cue for a <see cref="ReportFact"/>.</summary>
public enum ReportStatus
{
    /// <summary>No cue.</summary>
    None,

    /// <summary>Fine.</summary>
    Good,

    /// <summary>Worth a look.</summary>
    Watch,

    /// <summary>Needs action.</summary>
    Poor,
}

/// <summary>A whole report: title, headline facts and tables.</summary>
/// <param name="Title">Report title ("Model Health").</param>
/// <param name="Subtitle">Line under the title, for example the model name.</param>
/// <param name="GeneratedAt">When the data was read (local time).</param>
/// <param name="Facts">Headline figures.</param>
/// <param name="Tables">Detail tables, in order.</param>
public sealed record ReportDocument(
    string Title,
    string Subtitle,
    DateTime GeneratedAt,
    IReadOnlyList<ReportFact> Facts,
    IReadOnlyList<ReportTable> Tables)
{
    /// <summary>Who made it, printed in the footer ("AnonGee 3.1.0").</summary>
    public string Generator { get; init; } = "AnonGee";
}
