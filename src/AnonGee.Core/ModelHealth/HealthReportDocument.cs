using AnonGee.Core.Reports;

namespace AnonGee.Core.ModelHealth;

/// <summary>Turns a <see cref="HealthReport"/> into a <see cref="ReportDocument"/> for HTML and Excel export.</summary>
public static class HealthReportDocument
{
    /// <summary>Report title.</summary>
    public const string Title = "Model Health";

    /// <summary>Most element ids written into one cell; Excel cells hold at most 32,767 characters.</summary>
    public const int MaxIdsPerCell = 200;

    /// <summary>The export of <paramref name="report"/>: score and checks as facts, then one table per area.</summary>
    /// <param name="report">The evaluated report.</param>
    /// <param name="generator">Footer text, for example "AnonGee 3.1.0".</param>
    public static ReportDocument From(HealthReport report, string generator = "AnonGee")
    {
        ArgumentNullException.ThrowIfNull(report);

        var facts = new List<ReportFact>
        {
            new("Health score", $"{report.Score} / 100", ToReport(report.Rating), report.RatingText),
        };
        facts.AddRange(report.Metrics.Select(m => new ReportFact(m.Label, m.ValueText, ToReport(m.Status), m.GuideText)));

        var subtitle = string.IsNullOrEmpty(report.Scan.ModelPath) ? report.ModelName : $"{report.ModelName} · {report.Scan.ModelPath}";
        return new ReportDocument(Title, subtitle, report.Scan.ReadAt, facts,
        [
            Checks(report),
            Warnings(report),
            InPlace(report),
            Cad(report),
        ])
        {
            Generator = generator,
        };
    }

    /// <summary>"12; 15; 40" for the first <see cref="MaxIdsPerCell"/> ids, then "… (+n more)".</summary>
    public static string IdList(IReadOnlyList<long> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var shown = string.Join("; ", ids.Take(MaxIdsPerCell));
        return ids.Count > MaxIdsPerCell ? $"{shown} … (+{ids.Count - MaxIdsPerCell} more)" : shown;
    }

    private static ReportTable Checks(HealthReport report) => new(
        "Checks",
        ["Check", "Value", "Status", "Guide", "Why it matters"],
        report.Metrics.Select(m => (IReadOnlyList<object?>)[m.Label, m.Value, m.StatusText, m.GuideText, m.Rule.Advice]).ToList())
    {
        Description = "Every check behind the health score",
    };

    private static ReportTable Warnings(HealthReport report) => new(
        "Warnings",
        ["Warning", "Severity", "Count", "Elements", "Element ids"],
        report.WarningGroups.Select(g => (IReadOnlyList<object?>)[g.Description, g.Severity, g.Count, g.ElementCount, IdList(g.ElementIds)]).ToList())
    {
        Description = "Revit warnings by type, commonest first. Paste ids into Manage › Select by ID.",
        EmptyText = "No warnings.",
    };

    private static ReportTable InPlace(HealthReport report) => new(
        "In-place families",
        ["Family", "Category", "Instances", "Types", "Element ids"],
        report.InPlaceFamilies.Select(f => (IReadOnlyList<object?>)[f.Name, f.Category, f.PlacedInstanceCount, f.TypeCount, IdList(f.InstanceIds)]).ToList())
    {
        Description = "Model-in-place families, most instances first",
        EmptyText = "No in-place families.",
    };

    private static ReportTable Cad(HealthReport report) => new(
        "CAD files",
        ["File", "Kind", "Placement", "Level", "Pinned", "Workset", "Element id"],
        report.Cad.Select(c => (IReadOnlyList<object?>)[c.Name, c.KindText, c.PlacementText, c.LevelName, c.IsPinned, c.Workset, c.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)]).ToList())
    {
        Description = "Every placed CAD link and import",
        EmptyText = "No CAD files placed.",
    };

    private static ReportStatus ToReport(HealthStatus status) => status switch
    {
        HealthStatus.Good => ReportStatus.Good,
        HealthStatus.Watch => ReportStatus.Watch,
        HealthStatus.Poor => ReportStatus.Poor,
        _ => ReportStatus.None,
    };
}
