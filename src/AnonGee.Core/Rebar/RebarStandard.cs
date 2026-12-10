using System.Globalization;

namespace AnonGee.Core.Rebar;

/// <summary>The bar bending schedule standards the BBS Generator supports.</summary>
public enum RebarStandardKind
{
    /// <summary>IS 2502:2019 (India).</summary>
    IS,

    /// <summary>BS 8666:2020 (United Kingdom).</summary>
    BS,

    /// <summary>ACI 318-19 / ACI 315-18 / CRSI (United States).</summary>
    ACI,
}

/// <summary>One row of a standard's shape table.</summary>
/// <param name="Key">Revit shape family suffix the row is looked up by ("51" from "M_Rebar Shape 51").</param>
/// <param name="Code">The standard's own shape code written to the schedule.</param>
/// <param name="Dimensions">Dimension labels the shape uses.</param>
/// <param name="Formula">General cutting-length formula, for the shape reference table.</param>
/// <param name="Description">Plain-language shape name.</param>
public sealed record ShapeEntry(string Key, string Code, IReadOnlyList<string> Dimensions, string Formula, string Description);

/// <summary>
/// The rules one bar bending standard brings: unit weights, minimum bend diameters, bend
/// deductions, its shape table and the cutting-length formulas written to the calculation sheet.
/// </summary>
/// <remarks>Ported from <c>BBS Generator.pushbutton/standards/*.py</c>.</remarks>
public abstract class RebarStandard
{
    /// <summary>Which standard this is.</summary>
    public abstract RebarStandardKind Kind { get; }

    /// <summary>Full name shown to the user and written to the workbook ("IS 2502:2019").</summary>
    public abstract string Name { get; }

    /// <summary>Short key used in file names and revision sidecars ("IS").</summary>
    public string ShortName => Kind.ToString();

    /// <summary>Nominal unit weight per diameter, kg/m.</summary>
    public abstract IReadOnlyDictionary<int, double> UnitWeights { get; }

    /// <summary>Shape table in the standard's order (the first match wins when resolving).</summary>
    public abstract IReadOnlyList<ShapeEntry> Shapes { get; }

    /// <summary>Shape codes highlighted as common in the calculation sheet's reference table.</summary>
    public abstract IReadOnlyCollection<string> CommonShapes { get; }

    /// <summary>Minimum bend (mandrel) diameter in mm.</summary>
    /// <param name="diameterMm">Bar diameter.</param>
    /// <param name="isLink">True for links and stirrups.</param>
    public abstract int BendDiameterMm(int diameterMm, bool isLink = false);

    /// <summary>Length deducted for one bend of <paramref name="angleDegrees"/>, in mm.</summary>
    public abstract int BendDeductionPerBendMm(int diameterMm, int angleDegrees);

    /// <summary>The worked cutting-length formula for the calculation sheet (may span lines).</summary>
    /// <param name="shapeCode">Resolved shape code.</param>
    /// <param name="dimensions">Dimensions in mm by label; missing labels print as the letter.</param>
    /// <param name="diameterMm">Bar diameter.</param>
    public abstract string CuttingLengthFormula(string shapeCode, IReadOnlyDictionary<string, int> dimensions, int diameterMm);

    /// <summary>
    /// Unit weight for <paramref name="diameterMm"/>: the table value, or for a size the table
    /// lacks, the steel density formula w = π/4 · d² · 7850 kg/m (d in m), rounded to 3 places.
    /// </summary>
    public double UnitWeightKgPerM(int diameterMm) =>
        UnitWeights.TryGetValue(diameterMm, out var weight)
            ? weight
            : Math.Round(Math.PI / 4 * Math.Pow(diameterMm / 1000.0, 2) * 7850.0, 3);

    /// <summary>A dimension value, or its label when the bar does not have it ("A").</summary>
    protected static string Dim(IReadOnlyDictionary<string, int> dimensions, string label)
    {
        ArgumentNullException.ThrowIfNull(dimensions);
        return dimensions.TryGetValue(label, out var value) ? value.ToString(CultureInfo.InvariantCulture) : label;
    }

    /// <summary>The dimensions as the Python tool printed them: <c>{'A': 350, 'B': 200}</c>.</summary>
    protected static string DimsText(IReadOnlyDictionary<string, int> dimensions)
    {
        ArgumentNullException.ThrowIfNull(dimensions);
        return "{" + string.Join(", ", dimensions.OrderBy(d => d.Key, StringComparer.Ordinal).Select(d => $"'{d.Key}': {N(d.Value)}")) + "}";
    }

    /// <summary>Formats an integer for a formula string.</summary>
    protected static string N(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Builds a shape table row.</summary>
    protected static ShapeEntry Shape(string key, string code, string dims, string formula, string description) =>
        new(key, code, dims.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), formula, description);
}

/// <summary>The supported standards, by kind.</summary>
public static class RebarStandards
{
    /// <summary>IS 2502:2019.</summary>
    public static RebarStandard IS { get; } = new Is2502Standard();

    /// <summary>BS 8666:2020.</summary>
    public static RebarStandard BS { get; } = new Bs8666Standard();

    /// <summary>ACI 318-19 / CRSI.</summary>
    public static RebarStandard ACI { get; } = new Aci315Standard();

    /// <summary>Every standard, in the order the window lists them.</summary>
    public static IReadOnlyList<RebarStandard> All { get; } = [IS, BS, ACI];

    /// <summary>The standard of <paramref name="kind"/>.</summary>
    public static RebarStandard Get(RebarStandardKind kind) => kind switch
    {
        RebarStandardKind.IS => IS,
        RebarStandardKind.BS => BS,
        RebarStandardKind.ACI => ACI,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };
}
