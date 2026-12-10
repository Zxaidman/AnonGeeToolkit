using System.Globalization;
using AnonGee.Core.Elements;

namespace AnonGee.Core.ModelHealth;

/// <summary>One figure read from the model for a check.</summary>
/// <param name="Key">The rule it feeds (<see cref="HealthKeys"/>).</param>
/// <param name="Value">The figure, or null when it could not be measured (for example the size of a cloud model).</param>
/// <param name="ElementIds">Elements the user can select for this check; empty when none apply.</param>
/// <param name="Note">Why it is missing, or a short qualifier.</param>
public sealed record HealthMeasure(string Key, double? Value, IReadOnlyList<long> ElementIds, string? Note = null)
{
    /// <summary>A plain count with no selectable elements.</summary>
    public static HealthMeasure Count(string key, double value) => new(key, value, []);

    /// <summary>A figure that could not be read, with the reason.</summary>
    public static HealthMeasure Missing(string key, string reason) => new(key, null, [], reason);
}

/// <summary>Everything read from a model in one pass, as plain data. Filled in Revit, evaluated here.</summary>
/// <param name="ModelName">Model title.</param>
/// <param name="ModelPath">Path or cloud location, "" when never saved.</param>
/// <param name="ReadAt">When it was read (local time).</param>
/// <param name="Warnings">Every warning.</param>
/// <param name="Families">Every family and its usage.</param>
/// <param name="Cad">Every placed CAD file.</param>
/// <param name="Measures">Figures only Revit can give (size, purgeable, views...). Warnings, families and CAD figures are derived here.</param>
public sealed record HealthScan(
    string ModelName,
    string ModelPath,
    DateTime ReadAt,
    IReadOnlyList<WarningRecord> Warnings,
    IReadOnlyList<FamilyUsageInfo> Families,
    IReadOnlyList<CadInstanceInfo> Cad,
    IReadOnlyList<HealthMeasure> Measures);

/// <summary>One evaluated check.</summary>
/// <param name="Rule">The rule.</param>
/// <param name="Value">The figure, or null when not measured.</param>
/// <param name="Status">How it came out.</param>
/// <param name="ElementIds">Elements the user can select.</param>
/// <param name="Note">Reason it is missing, or a qualifier.</param>
public sealed record HealthMetric(HealthRule Rule, double? Value, HealthStatus Status, IReadOnlyList<long> ElementIds, string? Note)
{
    /// <summary>The check's name.</summary>
    public string Label => Rule.Label;

    /// <summary>"1,204", "312.4 MB", or "n/a".</summary>
    public string ValueText => Value is { } v
        ? v.ToString(Rule.Unit.Length > 0 ? "#,##0.#" : "#,##0", CultureInfo.InvariantCulture) + (Rule.Unit.Length > 0 ? " " + Rule.Unit : string.Empty)
        : "n/a";

    /// <summary>"Good", "Watch", "Poor" or "Info".</summary>
    public string StatusText => Status.ToString();

    /// <summary>"Aim for 100 or fewer", or the reason it was not measured.</summary>
    public string GuideText => Value is null ? Note ?? "Not measured" : Rule.Guide;

    /// <summary>True when the check has elements to select.</summary>
    public bool CanSelect => ElementIds.Count > 0;
}

/// <summary>A model's evaluated health: score, checks and the detail lists behind them.</summary>
public sealed class HealthReport
{
    /// <summary>Score at or above which the model is rated Good.</summary>
    public const int GoodScore = 80;

    /// <summary>Score at or above which the model is rated Fair (Watch).</summary>
    public const int FairScore = 60;

    private HealthReport(HealthScan scan, IReadOnlyList<HealthMetric> metrics, int score)
    {
        Scan = scan;
        Metrics = metrics;
        Score = score;
        Rating = score >= GoodScore ? HealthStatus.Good : score >= FairScore ? HealthStatus.Watch : HealthStatus.Poor;
        WarningGroups = WarningGrouping.Group(scan.Warnings);
        InPlaceFamilies = scan.Families.Where(f => f.IsInPlace)
            .OrderByDescending(f => f.PlacedInstanceCount)
            .ThenBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>What was read.</summary>
    public HealthScan Scan { get; }

    /// <summary>Model title.</summary>
    public string ModelName => Scan.ModelName;

    /// <summary>0 (worst) to 100 (no check past its healthy range).</summary>
    public int Score { get; }

    /// <summary>Good (80+), Watch (60-79, shown as Fair) or Poor.</summary>
    public HealthStatus Rating { get; }

    /// <summary>"Good", "Fair" or "Poor".</summary>
    public string RatingText => Rating switch
    {
        HealthStatus.Good => "Good",
        HealthStatus.Watch => "Fair",
        _ => "Poor",
    };

    /// <summary>Every check that had a figure or a reason, in rule order.</summary>
    public IReadOnlyList<HealthMetric> Metrics { get; }

    /// <summary>Warnings by type, commonest first.</summary>
    public IReadOnlyList<WarningGroup> WarningGroups { get; }

    /// <summary>In-place families, most instances first.</summary>
    public IReadOnlyList<FamilyUsageInfo> InPlaceFamilies { get; }

    /// <summary>Placed CAD files, in id order.</summary>
    public IReadOnlyList<CadInstanceInfo> Cad => Scan.Cad;

    /// <summary>The check with <paramref name="key"/>, or null.</summary>
    public HealthMetric? Metric(string key) => Metrics.FirstOrDefault(m => m.Rule.Key == key);

    /// <summary>Evaluates <paramref name="scan"/> against <paramref name="rules"/> (the built-in ones by default).</summary>
    /// <remarks>
    /// Score = 100 × (1 − Σ weight × penalty / Σ weight) over the scored checks that were
    /// measured. A check that could not be measured is listed but neither helps nor hurts.
    /// </remarks>
    public static HealthReport Build(HealthScan scan, IReadOnlyList<HealthRule>? rules = null)
    {
        ArgumentNullException.ThrowIfNull(scan);
        rules ??= HealthRules.Default;

        var measures = Derive(scan).ToDictionary(m => m.Key, StringComparer.Ordinal);
        foreach (var measure in scan.Measures)
        {
            measures[measure.Key] = measure; // Revit's own figure wins over a derived one.
        }

        var metrics = new List<HealthMetric>();
        double weighted = 0, total = 0;
        foreach (var rule in rules)
        {
            if (!measures.TryGetValue(rule.Key, out var measure))
            {
                continue;
            }

            if (measure.Value is not { } value)
            {
                metrics.Add(new HealthMetric(rule, null, HealthStatus.Info, measure.ElementIds, measure.Note));
                continue;
            }

            metrics.Add(new HealthMetric(rule, value, rule.StatusOf(value), measure.ElementIds, measure.Note));
            if (!rule.IsInformational)
            {
                weighted += rule.Weight * rule.PenaltyOf(value);
                total += rule.Weight;
            }
        }

        var score = total <= 0 ? 100 : (int)Math.Round(100 * (1 - (weighted / total)), MidpointRounding.AwayFromZero);
        return new HealthReport(scan, metrics, score);
    }

    /// <summary>The figures that follow from the lists alone.</summary>
    private static IEnumerable<HealthMeasure> Derive(HealthScan scan)
    {
        var warnings = WarningGrouping.Group(scan.Warnings);
        yield return new HealthMeasure(HealthKeys.Warnings, scan.Warnings.Count, warnings.SelectMany(g => g.ElementIds).Distinct().Order().ToList());

        var inPlace = scan.Families.Where(f => f.IsInPlace).ToList();
        yield return new HealthMeasure(HealthKeys.InPlace, inPlace.Sum(f => f.PlacedInstanceCount), inPlace.SelectMany(f => f.InstanceIds).Order().ToList());

        var imports = scan.Cad.Where(c => !c.IsLinked).Select(c => c.Id).ToList();
        yield return new HealthMeasure(HealthKeys.CadImports, imports.Count, imports);

        var in3D = scan.Cad.Where(c => !c.IsViewSpecific).Select(c => c.Id).ToList();
        yield return new HealthMeasure(HealthKeys.CadIn3D, in3D.Count, in3D);

        yield return HealthMeasure.Count(HealthKeys.Families, scan.Families.Count);
        yield return HealthMeasure.Count(HealthKeys.FamiliesNotPlaced, scan.Families.Count(f => f.HasNoPlacedInstances));
    }
}
