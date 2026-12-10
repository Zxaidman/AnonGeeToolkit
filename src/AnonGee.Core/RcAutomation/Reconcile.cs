using AnonGee.Core.Structural;

namespace AnonGee.Core.RcAutomation;

/// <summary>How a geometric difference on an existing element would be resolved.</summary>
public enum ReconcileStrategy
{
    /// <summary>Edit the sketch in place. Safe only with no dependents. Not built.</summary>
    SketchEdit,

    /// <summary>Create the corrected element, move dependents across, retire the old one last. Not built.</summary>
    RecreateAndRehost,

    /// <summary>Say what differs and change nothing. The only strategy in force.</summary>
    ReportOnly,
}

/// <summary>Which side of a disagreement is used.</summary>
public enum ReconcileSource
{
    /// <summary>The schedule (the default everywhere).</summary>
    Excel,

    /// <summary>The model.</summary>
    Model,
}

/// <summary>
/// One field where the workbook and the model may disagree. A model value of null means
/// the model has nothing to say, which is not a disagreement.
/// </summary>
public sealed class Difference
{
    /// <summary>Creates a comparison of one field.</summary>
    public Difference(string field, double? excelValue, double? modelValue, double tolerance)
    {
        Field = field;
        ExcelValue = excelValue;
        ModelValue = modelValue;
        Tolerance = tolerance;
        Differs = excelValue is not null && modelValue is not null && Math.Abs(excelValue.Value - modelValue.Value) > tolerance;
    }

    /// <summary>The field.</summary>
    public string Field { get; }

    /// <summary>The schedule's value.</summary>
    public double? ExcelValue { get; }

    /// <summary>The model's value.</summary>
    public double? ModelValue { get; }

    /// <summary>The tolerance it was compared at.</summary>
    public double Tolerance { get; }

    /// <summary>True only when both sides have a value and they disagree.</summary>
    public bool Differs { get; }

    /// <summary>What the grid calls the field.</summary>
    public string Label => Reconcile.LabelFor(Field);

    /// <summary>True when resolving this means changing the element, not a parameter.</summary>
    public bool IsGeometric => Reconcile.GeometricFields.Contains(Field);

    /// <summary>"Length: 3000 in the schedule, 3200 in the model".</summary>
    public string Describe() => $"{Label}: {Reconcile.Format(ExcelValue)} in the schedule, {Reconcile.Format(ModelValue)} in the model";
}

/// <summary>One element's comparison, and the choice of which side wins (Excel by default).</summary>
public sealed class Reconciliation
{
    /// <summary>Creates a reconciliation.</summary>
    public Reconciliation(string key, string category, IEnumerable<Difference>? differences, ReconcileSource source = ReconcileSource.Excel, bool isUserChoice = false)
    {
        Key = key;
        Category = category;
        Differences = [.. differences ?? []];
        Source = source;
        IsUserChoice = isUserChoice;
    }

    /// <summary>How the row is named.</summary>
    public string Key { get; }

    /// <summary>Footing, Column or Rebar.</summary>
    public string Category { get; }

    /// <summary>Every compared field.</summary>
    public IReadOnlyList<Difference> Differences { get; }

    /// <summary>The side chosen.</summary>
    public ReconcileSource Source { get; private set; }

    /// <summary>True when the user moved the choice.</summary>
    public bool IsUserChoice { get; private set; }

    /// <summary>Only the fields that disagree.</summary>
    public IReadOnlyList<Difference> Conflicts => Differences.Where(d => d.Differs).ToList();

    /// <summary>True when nothing disagrees.</summary>
    public bool Agrees => Conflicts.Count == 0;

    /// <summary>How many fields disagree.</summary>
    public int FieldCount => Conflicts.Count;

    /// <summary>Differences that would require the element itself to change.</summary>
    public IReadOnlyList<Difference> GeometricConflicts => Conflicts.Where(d => d.IsGeometric).ToList();

    /// <summary>Differences resolvable by setting a parameter.</summary>
    public IReadOnlyList<Difference> ActionableConflicts => Conflicts.Where(d => !d.IsGeometric).ToList();

    /// <summary>True when this row differs in ways nothing will act on yet.</summary>
    public bool IsReportOnly => GeometricConflicts.Count > 0 && Strategy() == ReconcileStrategy.ReportOnly;

    /// <summary>How this row's geometric differences would be resolved, or null when there are none.</summary>
    public ReconcileStrategy? Strategy(bool hasDependents = false) =>
        GeometricConflicts.Count == 0 ? null : Reconcile.StrategyFor(hasDependents);

    /// <summary>Picks a side.</summary>
    public Reconciliation Choose(ReconcileSource source)
    {
        Source = source;
        IsUserChoice = true;
        return this;
    }

    /// <summary>
    /// The value to build with: the chosen side, falling back to the other when it has nothing.
    /// </summary>
    public double? Resolved(string field)
    {
        var d = Differences.FirstOrDefault(x => x.Field == field);
        if (d is null)
        {
            return null;
        }

        return Source == ReconcileSource.Model ? d.ModelValue ?? d.ExcelValue : d.ExcelValue ?? d.ModelValue;
    }

    /// <summary>Every compared field's resolved value.</summary>
    public IReadOnlyDictionary<string, double?> ResolvedValues() => Differences.ToDictionary(d => d.Field, d => Resolved(d.Field), StringComparer.Ordinal);

    /// <summary>A sentence for the report; never implies a change that did not happen.</summary>
    public string Describe()
    {
        if (Agrees)
        {
            return $"{Key} matches the schedule.";
        }

        var text = $"{Key}: {string.Join("; ", Conflicts.Select(d => d.Describe()))} — using the {Source.ToString().ToLowerInvariant()}.";
        if (IsReportOnly)
        {
            text += $" Reported only — {string.Join(", ", GeometricConflicts.Select(d => d.Label.ToLowerInvariant()))} would have to change in the model, which this release does not do.";
        }

        return text;
    }
}

/// <summary>Counts for the log and report header.</summary>
/// <param name="Compared">Elements compared.</param>
/// <param name="Matching">Elements agreeing.</param>
/// <param name="Differing">Elements differing.</param>
/// <param name="UsingExcel">Differing rows resolved to the schedule.</param>
/// <param name="UsingModel">Differing rows resolved to the model.</param>
/// <param name="UserDecided">Differing rows the user decided.</param>
/// <param name="ReportOnly">Differing rows nothing will act on.</param>
public sealed record ReconcileSummary(int Compared, int Matching, int Differing, int UsingExcel, int UsingModel, int UserDecided, int ReportOnly);

/// <summary>
/// Compares what the model holds against what the schedule says, field by field, and carries
/// the choice of which side wins without making it. Ported from <c>rc_automation/reconcile.py</c>.
/// </summary>
/// <remarks>
/// Phase 3 rule, recorded here for whoever turns it on: (1) nothing depends on the element →
/// edit the sketch in place; (2) something does → create the corrected element alongside,
/// capture-recreate-verify each dependent (Revit has no re-host), retire the old one last;
/// (3) neither is safe → report only. Today every geometric difference is report-only.
/// </remarks>
public static class Reconcile
{
    /// <summary>Set while no geometry is ever rewritten; flipping it switches rules 1 and 2 on.</summary>
    public const bool GeometryChangesAreDeferred = true;

    /// <summary>Lengths within this are the same: under half a millimetre is unit-conversion noise.</summary>
    public const double DefaultToleranceMm = 0.5;

    /// <summary>Fields whose value is the element's geometry.</summary>
    public static readonly IReadOnlyList<string> GeometricFields = ["length_mm", "width_mm", "thickness_mm", "depth_mm", "rotation_deg", "outline"];

    /// <summary>Compared exactly: "about 12 bars" is not a thing.</summary>
    public static readonly IReadOnlyList<string> ExactFields = ["count", "diameter_mm"];

    private static readonly (string Field, string Label)[] FieldLabels =
    [
        ("length_mm", "Length"), ("width_mm", "Width"), ("thickness_mm", "Thickness"), ("depth_mm", "Depth"),
        ("cover_mm", "Cover"), ("cover_top_mm", "Top cover"), ("cover_bottom_mm", "Bottom cover"), ("cover_side_mm", "Side cover"),
        ("diameter_mm", "Diameter"), ("spacing_mm", "Spacing"), ("count", "Count"), ("rotation_deg", "Rotation"),
    ];

    /// <summary>What a strategy is called.</summary>
    public static string StrategyLabel(ReconcileStrategy strategy) => strategy switch
    {
        ReconcileStrategy.SketchEdit => "Edit the sketch in place",
        ReconcileStrategy.RecreateAndRehost => "Recreate and move dependents across",
        _ => "Report only — the model is not changed",
    };

    /// <summary>Which rule applies to a geometric difference: report-only while geometry changes are deferred.</summary>
#pragma warning disable CS0162 // The deferred branch is the recorded phase 3 rule, kept for whoever turns it on.
    public static ReconcileStrategy StrategyFor(bool hasDependents)
    {
        if (GeometryChangesAreDeferred)
        {
            return ReconcileStrategy.ReportOnly;
        }

        return hasDependents ? ReconcileStrategy.RecreateAndRehost : ReconcileStrategy.SketchEdit;
    }
#pragma warning restore CS0162

    /// <summary>What the grid calls a field.</summary>
    public static string LabelFor(string field) => FieldLabels.FirstOrDefault(f => f.Field == field).Label ?? field;

    /// <summary>
    /// A reconciliation for one element. Only fields present in the schedule's values are
    /// compared by default: a model knowing more is not disagreeing.
    /// </summary>
    public static Reconciliation Compare(
        string key, string category, IReadOnlyDictionary<string, double?>? excelValues, IReadOnlyDictionary<string, double?>? modelValues, IReadOnlyList<string>? fields = null, double tolerance = DefaultToleranceMm)
    {
        excelValues ??= new Dictionary<string, double?>();
        modelValues ??= new Dictionary<string, double?>();
        fields ??= [.. FieldLabels.Select(f => f.Field).Where(excelValues.ContainsKey), .. excelValues.Keys.Where(k => FieldLabels.All(f => f.Field != k))];
        var differences = fields.Select(f => new Difference(f, excelValues.GetValueOrDefault(f), modelValues.GetValueOrDefault(f), ExactFields.Contains(f) ? 0.0 : tolerance));
        return new Reconciliation(key, category, differences);
    }

    /// <summary>Reconciles one placed footing against the element found for it.</summary>
    public static Reconciliation CompareFooting(FootingPlacement? placement, FootingType? footingType, IReadOnlyDictionary<string, double?>? modelValues, double? tolerance = null)
    {
        var excel = new Dictionary<string, double?>(StringComparer.Ordinal)
        {
            ["length_mm"] = footingType?.LengthMm,
            ["width_mm"] = footingType?.WidthMm,
            ["thickness_mm"] = footingType?.ThicknessMm,
            ["cover_top_mm"] = footingType?.CoverTopMm,
            ["cover_bottom_mm"] = footingType?.CoverBottomMm,
            ["cover_side_mm"] = footingType?.CoverSideMm,
            ["rotation_deg"] = placement?.RotationDegrees,
        };
        return Compare(placement?.Mark ?? footingType?.TypeMark ?? "?", "Footing", excel, modelValues, tolerance: tolerance ?? DefaultToleranceMm);
    }

    /// <summary>Reconciles one placed column against the element found for it.</summary>
    public static Reconciliation CompareColumn(ColumnPlacement? placement, ColumnType? columnType, IReadOnlyDictionary<string, double?>? modelValues, double? tolerance = null)
    {
        var excel = new Dictionary<string, double?>(StringComparer.Ordinal)
        {
            ["width_mm"] = columnType?.WidthMm,
            ["depth_mm"] = columnType?.DepthMm,
            ["cover_mm"] = columnType?.CoverMm,
            ["rotation_deg"] = placement?.RotationDegrees,
        };
        return Compare(placement?.Mark ?? columnType?.TypeMark ?? "?", "Column", excel, modelValues, tolerance: tolerance ?? DefaultToleranceMm);
    }

    /// <summary>Reconciles one scheduled bar set against the bars found on the host.</summary>
    public static Reconciliation CompareRebar(RebarRow row, IReadOnlyDictionary<string, double?>? modelValues, double? tolerance = null)
    {
        ArgumentNullException.ThrowIfNull(row);
        var excel = new Dictionary<string, double?>(StringComparer.Ordinal)
        {
            ["diameter_mm"] = row.DiameterMm,
            ["spacing_mm"] = row.SpacingMm,
            ["count"] = row.Count,
        };
        var which = row switch
        {
            FootingRebarRow f when f.Layer.Length > 0 => f.Layer,
            ColumnRebarRow c => c.BarRole,
            _ => string.Empty,
        };
        return Compare($"{row.TypeMark} {which}".Trim(), "Rebar", excel, modelValues, tolerance: tolerance ?? DefaultToleranceMm);
    }

    /// <summary>Counts for the log and the report header.</summary>
    public static ReconcileSummary Summarise(IEnumerable<Reconciliation>? reconciliations)
    {
        var items = reconciliations?.ToList() ?? [];
        var conflicted = items.Where(r => r.Conflicts.Count > 0).ToList();
        return new ReconcileSummary(
            items.Count,
            items.Count - conflicted.Count,
            conflicted.Count,
            conflicted.Count(r => r.Source == ReconcileSource.Excel),
            conflicted.Count(r => r.Source == ReconcileSource.Model),
            conflicted.Count(r => r.IsUserChoice),
            conflicted.Count(r => r.IsReportOnly));
    }

    /// <summary>
    /// One Info per differing element. Differences are not warnings: a model disagreeing with
    /// its schedule is the normal reason to run this.
    /// </summary>
    public static IReadOnlyList<ScheduleIssue> IssuesFor(IEnumerable<Reconciliation>? reconciliations) =>
        (reconciliations ?? []).Where(r => r.Conflicts.Count > 0).Select(r => ScheduleIssue.Info(r.Describe())).ToList();

    internal static string Format(double? value) => value is null ? "—" : ScheduleText.G(value.Value);
}
