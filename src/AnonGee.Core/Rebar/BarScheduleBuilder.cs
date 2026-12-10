namespace AnonGee.Core.Rebar;

/// <summary>What the model says about one rebar element, before any standard is applied.</summary>
/// <remarks>Read in Revit; everything after this point is pure and tested.</remarks>
public sealed record RawBar
{
    /// <summary>The Revit element id.</summary>
    public required long ElementId { get; init; }

    /// <summary>Bar mark from the model, or null/empty when the bar is unmarked.</summary>
    public string? BarMark { get; init; }

    /// <summary>Host member name.</summary>
    public required string MemberName { get; init; }

    /// <summary>Member type (host category word or the member parameter's value).</summary>
    public required string MemberType { get; init; }

    /// <summary>Level name.</summary>
    public required string FloorLevel { get; init; }

    /// <summary>Bar type text from the model, or null to use "T&lt;dia&gt;".</summary>
    public string? BarTypeName { get; init; }

    /// <summary>Bar diameter, mm.</summary>
    public required int DiameterMm { get; init; }

    /// <summary>Shape name (shape family name, or the shape override parameter's text).</summary>
    public required string ShapeName { get; init; }

    /// <summary>Dimensions in mm by label.</summary>
    public IReadOnlyDictionary<string, int> Dimensions { get; init; } = new Dictionary<string, int>();

    /// <summary>Cutting length of one bar, mm; 0 when unknown.</summary>
    public int CuttingLengthMm { get; init; }

    /// <summary>Number of bars in the set (at least 1).</summary>
    public int NumberOfBars { get; init; } = 1;

    /// <summary>Detail text.</summary>
    public string BarDetail { get; init; } = string.Empty;
}

/// <summary>Which bars a schedule includes. An empty or null set means "no filter".</summary>
/// <param name="Levels">Level names to keep.</param>
/// <param name="MemberTypes">Member types to keep.</param>
/// <param name="Diameters">Diameters (mm) to keep.</param>
public sealed record BarFilter(
    IReadOnlySet<string>? Levels = null,
    IReadOnlySet<string>? MemberTypes = null,
    IReadOnlySet<int>? Diameters = null)
{
    /// <summary>True when <paramref name="bar"/> passes every filter.</summary>
    public bool Accepts(RawBar bar)
    {
        ArgumentNullException.ThrowIfNull(bar);
        return (Levels is not { Count: > 0 } || Levels.Contains(bar.FloorLevel))
            && (MemberTypes is not { Count: > 0 } || MemberTypes.Contains(bar.MemberType))
            && (Diameters is not { Count: > 0 } || Diameters.Contains(bar.DiameterMm));
    }
}

/// <summary>Bars ready for the schedule, and what the user should check.</summary>
/// <param name="Records">Scheduled bars, in model order.</param>
/// <param name="Warnings">"⚠ B3-T12-01 (B3): cutting length = 0" and similar.</param>
public sealed record BarSchedule(IReadOnlyList<BarRecord> Records, IReadOnlyList<string> Warnings)
{
    /// <summary>Total weight, kg.</summary>
    public double TotalWeightKg => Records.Sum(r => r.TotalWeightKg);
}

/// <summary>Turns raw model bars into schedule records for one standard.</summary>
/// <remarks>Ported from <c>read_bars</c> in <c>core/rebar_reader.py</c> (the part that needs no Revit).</remarks>
public static class BarScheduleBuilder
{
    /// <summary>Filters, marks, resolves shapes, and computes lengths and weights.</summary>
    /// <param name="bars">Bars as read from the model, in model order.</param>
    /// <param name="standard">The schedule's standard.</param>
    /// <param name="filter">Level, member and diameter filter (applied before auto-marking, so numbering has no gaps).</param>
    /// <param name="shapeOverrides">Optional shape name → code overrides.</param>
    public static BarSchedule Build(
        IEnumerable<RawBar> bars,
        RebarStandard standard,
        BarFilter? filter = null,
        IReadOnlyDictionary<string, string>? shapeOverrides = null)
    {
        ArgumentNullException.ThrowIfNull(bars);
        ArgumentNullException.ThrowIfNull(standard);
        filter ??= new BarFilter();
        var marks = new AutoMarkGenerator();
        var records = new List<BarRecord>();
        var warnings = new List<string>();

        foreach (var bar in bars)
        {
            if (!filter.Accepts(bar))
            {
                continue;
            }

            var record = BuildOne(bar, standard, marks, shapeOverrides);
            records.Add(record);
            if (record.CuttingLengthMm == 0)
            {
                warnings.Add($"⚠ {record.BarMark} ({record.MemberName}): cutting length = 0");
            }
        }

        return new BarSchedule(records, warnings);
    }

    private static BarRecord BuildOne(RawBar bar, RebarStandard standard, AutoMarkGenerator marks, IReadOnlyDictionary<string, string>? shapeOverrides)
    {
        var mark = string.IsNullOrWhiteSpace(bar.BarMark)
            ? marks.GetOrCreate(bar.ElementId, bar.MemberName, bar.DiameterMm)
            : bar.BarMark.Trim();
        var shape = ShapeResolver.Resolve(bar.ShapeName, standard, shapeOverrides);
        var count = Math.Max(1, bar.NumberOfBars);
        var totalLength = (long)bar.CuttingLengthMm * count;
        var unitWeight = standard.UnitWeightKgPerM(bar.DiameterMm);

        return new BarRecord
        {
            BarMark = mark,
            MemberName = bar.MemberName,
            MemberType = bar.MemberType,
            FloorLevel = bar.FloorLevel,
            BarTypeName = string.IsNullOrWhiteSpace(bar.BarTypeName) ? BarRecord.DiameterLabelOf(bar.DiameterMm) : bar.BarTypeName.Trim(),
            DiameterMm = bar.DiameterMm,
            ShapeCode = shape.Code,
            ShapeDescription = shape.Description,
            Dimensions = bar.Dimensions,
            CuttingLengthMm = bar.CuttingLengthMm,
            BendDeductionMm = BendDeduction.EstimateMm(shape.Code, bar.DiameterMm, standard),
            BendDiameterMm = standard.BendDiameterMm(bar.DiameterMm),
            NumberOfBars = count,
            TotalLengthMm = totalLength,
            UnitWeightKgPerM = unitWeight,
            TotalWeightKg = Math.Round(totalLength / 1000.0 * unitWeight, 3),
            Standard = standard.ShortName,
            ElementId = bar.ElementId,
            Formula = standard.CuttingLengthFormula(shape.Code, bar.Dimensions, bar.DiameterMm),
            BarDetail = bar.BarDetail,
        };
    }
}
