using AnonGee.Core.Bridge;
using AnonGee.Core.Structural;

namespace AnonGee.Features.Modeling.Bridge.Commands;

/// <summary>What a placement command's write half is handed: the whole workbook, its unit, and the run's findings.</summary>
/// <remarks>Ported from the <c>context</c> dict and the helpers of <c>commands/_sheets.py</c>.</remarks>
internal sealed class PlacementContext
{
    /// <summary>Creates the context of one run.</summary>
    public PlacementContext(IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>> sheets, SheetUnit units, string sheet, string workbook, List<BridgeFinding> findings)
    {
        Sheets = sheets;
        Units = units;
        Sheet = sheet;
        Workbook = workbook;
        Findings = findings;
    }

    /// <summary>Every sheet of the workbook.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>> Sheets { get; }

    /// <summary>The job's unit.</summary>
    public SheetUnit Units { get; }

    /// <summary>The placement sheet being run.</summary>
    public string Sheet { get; }

    /// <summary>The workbook path.</summary>
    public string Workbook { get; }

    /// <summary>The run's findings; the write half appends to them.</summary>
    public List<BridgeFinding> Findings { get; }

    /// <summary>Once-only notes already given in this run.</summary>
    public HashSet<string> Reported { get; } = new(StringComparer.Ordinal);

    /// <summary>Adds a finding against a row of the placement sheet (sheet and column left blank, as the Python did).</summary>
    public void Add(string severity, int? row, string message) => Findings.Add(BridgeFinding.Of(severity, row, message));

    /// <summary>Adds a note once per run: false when it was already given.</summary>
    public bool AddOnce(string key, string severity, int? row, string message)
    {
        if (!Reported.Add(key))
        {
            return false;
        }

        Add(severity, row, message);
        return true;
    }

    /// <summary>One sheet, matched the way a person would spell it, or null.</summary>
    public IReadOnlyList<IReadOnlyList<string>>? SheetOf(string name) => WorkbookSheets.Sheet(Sheets, name);

    /// <summary>
    /// Folded type mark to sizes, from the named TYPES sheet. This is what lets a type the model
    /// does not have be made rather than refused: without a size there is nothing to make.
    /// </summary>
    public IReadOnlyDictionary<string, TypeSizes> Sizes(string sheetName, string? missingNote = null)
    {
        var grid = SheetOf(sheetName);
        if (grid is null)
        {
            Add("Warning", null, missingNote ?? $"this workbook has no {sheetName} sheet, so a type the model does not have cannot be created");
            return new Dictionary<string, TypeSizes>(StringComparer.Ordinal);
        }

        var (found, issues) = Placement.ParseTypes(grid, sheetName, Units);
        Findings.AddRange(BridgeFinding.FromIssues(issues));
        return found;
    }

    /// <summary>The NAMING patterns. Optional: a workbook without the sheet gets the defaults, silently.</summary>
    public IReadOnlyDictionary<string, string> Naming()
    {
        var (patterns, issues) = NamingPatterns.Parse(SheetOf(NamingPatterns.Sheet));
        Findings.AddRange(BridgeFinding.FromIssues(issues));
        return patterns;
    }

    /// <summary>
    /// What to call a type that has to be created: the house pattern, unless a value it needs is
    /// missing, in which case the workbook's own TypeMark.
    /// </summary>
    public static string TypeName(IReadOnlyDictionary<string, string> patterns, string key, string wanted, params (string Name, double? Value)[] values)
    {
        if (values.Length == 0 || values.Any(v => v.Value is null))
        {
            return wanted;
        }

        var rendered = NamingPatterns.Render(patterns, key, values.ToDictionary(v => v.Name, v => (object?)v.Value!.Value, StringComparer.Ordinal));
        return rendered.Length > 0 ? rendered : wanted;
    }

    /// <summary>
    /// The schedule labels for this sheet's rows, and a warning for every label that two sections
    /// would share.
    /// </summary>
    public IReadOnlyDictionary<string, string> Labels(IEnumerable<PlacementRow> rows, IReadOnlyDictionary<string, string> patterns, string key)
    {
        var labels = ScheduleLabels.Labels(rows, patterns, key);
        foreach (var (label, sharing) in ScheduleLabels.Collisions(labels))
        {
            Add("Warning", null, ScheduleLabels.CollisionMessage(label, sharing, key));
        }

        return labels;
    }

    /// <summary>A mark writer for this run, using the parameters INFO names.</summary>
    public MarkWriter Marks() => new(ScheduleLabels.Candidates(Sheets), Findings, Reported);
}
