using System.Globalization;

namespace AnonGee.Core.Structural;

/// <summary>How serious a finding about a schedule is. The order is the order a report lists them.</summary>
public enum IssueSeverity
{
    /// <summary>Blocks a run. The workbook cannot be acted on until it is fixed.</summary>
    Error = 0,

    /// <summary>A run is allowed. Something is odd and worth a look.</summary>
    Warning = 1,

    /// <summary>Counts, assumptions, and decisions taken on the user's behalf.</summary>
    Info = 2,
}

/// <summary>
/// One finding about a schedule, addressed to the cell it came from where that is known.
/// </summary>
/// <remarks>
/// <see cref="Row"/> is the spreadsheet row the user sees in Excel: 1-based and counting
/// the header, so it can be typed straight into the Name Box. Shared by every schedule
/// reader (RC Automation, the Excel bridge's level, grid and placement sheets).
/// </remarks>
/// <param name="Severity">Error, warning or note.</param>
/// <param name="Message">One sentence the user can act on.</param>
/// <param name="Sheet">The sheet, if the finding is about one.</param>
/// <param name="Row">The Excel row number, if the finding is about one row.</param>
/// <param name="Column">The column heading, if the finding is about one cell.</param>
public sealed record ScheduleIssue(
    IssueSeverity Severity, string Message, string? Sheet = null, int? Row = null, string? Column = null)
{
    /// <summary>True for an <see cref="IssueSeverity.Error"/>.</summary>
    public bool IsError => Severity == IssueSeverity.Error;

    /// <summary>"Error", "Warning" or "Info", as the grid shows it.</summary>
    public string SeverityText => Severity.ToString();

    /// <summary>"FOOTING_REBAR row 7 · Diameter", or as much of it as is known.</summary>
    public string Location()
    {
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(Sheet))
        {
            parts.Add(Sheet);
        }

        if (Row is not null)
        {
            parts.Add("row " + Row.Value.ToString(CultureInfo.InvariantCulture));
        }

        var text = string.Join(" ", parts);
        if (!string.IsNullOrEmpty(Column))
        {
            text = text.Length > 0 ? $"{text} · {Column}" : Column;
        }

        return text;
    }

    /// <summary>"Location — message", or the message alone.</summary>
    public override string ToString()
    {
        var where = Location();
        return where.Length > 0 ? $"{where} — {Message}" : Message;
    }

    /// <summary>An error.</summary>
    public static ScheduleIssue Error(string message, string? sheet = null, int? row = null, string? column = null) =>
        new(IssueSeverity.Error, message, sheet, row, column);

    /// <summary>A warning.</summary>
    public static ScheduleIssue Warning(string message, string? sheet = null, int? row = null, string? column = null) =>
        new(IssueSeverity.Warning, message, sheet, row, column);

    /// <summary>A note.</summary>
    public static ScheduleIssue Info(string message, string? sheet = null, int? row = null, string? column = null) =>
        new(IssueSeverity.Info, message, sheet, row, column);
}

/// <summary>Sorting and counting findings.</summary>
public static class ScheduleIssues
{
    /// <summary>
    /// Errors first, then warnings, then notes; the original order kept within each.
    /// Stable on purpose: inside one severity the sheet-then-row order the reader produced
    /// is already the order the user will work through the file.
    /// </summary>
    public static IReadOnlyList<ScheduleIssue> Sort(IEnumerable<ScheduleIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(issues);
        return issues.OrderBy(i => (int)i.Severity).ToList();
    }

    /// <summary>How many of each severity, including the ones at zero.</summary>
    public static IReadOnlyDictionary<IssueSeverity, int> CountBySeverity(IEnumerable<ScheduleIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(issues);
        var counts = new Dictionary<IssueSeverity, int>
        {
            [IssueSeverity.Error] = 0,
            [IssueSeverity.Warning] = 0,
            [IssueSeverity.Info] = 0,
        };
        foreach (var issue in issues)
        {
            counts[issue.Severity]++;
        }

        return counts;
    }

    /// <summary>True when any finding is an error.</summary>
    public static bool HasErrors(IEnumerable<ScheduleIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(issues);
        return issues.Any(i => i.IsError);
    }
}
