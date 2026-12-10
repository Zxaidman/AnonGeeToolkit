using System.Globalization;
using System.Text.RegularExpressions;

namespace AnonGee.Core.Inp;

/// <summary>What kind of element a take-off row is.</summary>
public enum TakeOffKind
{
    /// <summary>A structural column.</summary>
    Column,

    /// <summary>A beam.</summary>
    Beam,

    /// <summary>A floor or slab.</summary>
    Slab,
}

/// <summary>One element as the take-off measures it. Lengths in mm or m as named.</summary>
/// <param name="Kind">Column, beam or slab.</param>
/// <param name="Mark">Comments, else Mark, else "Id n".</param>
/// <param name="Level">Its level's name, or "-".</param>
/// <param name="LevelElevation">For sorting.</param>
/// <param name="Type">Type name.</param>
/// <param name="Material">Structural material name, or "-".</param>
/// <param name="BMm">Section width (columns, beams).</param>
/// <param name="HMm">Section depth (columns, beams).</param>
/// <param name="LengthM">Height (column) or length (beam).</param>
/// <param name="ThicknessMm">Slab thickness.</param>
/// <param name="AreaM2">Slab area.</param>
/// <param name="VolumeM3">Net concrete volume, after joins.</param>
public sealed record TakeOffItem(
    TakeOffKind Kind, string Mark, string Level, double LevelElevation, string Type, string Material,
    double BMm, double HMm, double LengthM, double ThicknessMm, double AreaM2, double VolumeM3)
{
    /// <summary>
    /// Formwork, m²: a column's four sides, a beam's soffit and two sides, a slab's soffit.
    /// Estimates, as the workbook says.
    /// </summary>
    public double FormworkM2 => Kind switch
    {
        TakeOffKind.Column => 2.0 * ((BMm / 1000.0) + (HMm / 1000.0)) * LengthM,
        TakeOffKind.Beam => ((BMm / 1000.0) + (2.0 * HMm / 1000.0)) * LengthM,
        _ => AreaM2,
    };
}

/// <summary>One line of the bill of quantities.</summary>
/// <param name="Item">Item number.</param>
/// <param name="Description">What it is.</param>
/// <param name="Unit">Cu.m, Sq.m or kg.</param>
/// <param name="Quantity">How much.</param>
/// <param name="Rate">Rs per unit.</param>
public sealed record BoqLine(int Item, string Description, string Unit, double Quantity, double Rate)
{
    /// <summary>Quantity times rate.</summary>
    public double Amount => Quantity * Rate;
}

/// <summary>Totals for one category.</summary>
/// <param name="Count">How many.</param>
/// <param name="VolumeM3">Concrete.</param>
/// <param name="FormworkM2">Formwork.</param>
/// <param name="LengthM">Running length (columns, beams).</param>
/// <param name="AreaM2">Area (slabs).</param>
/// <param name="SteelKg">Reinforcement, estimated from the volume.</param>
public sealed record TakeOffTotals(int Count, double VolumeM3, double FormworkM2, double LengthM, double AreaM2, double SteelKg);

/// <summary>
/// The BOQ and material take-off FramewinToBIM writes after a run: concrete (net solid volume,
/// after joins, so nothing is counted twice), formwork and an estimate of steel.
/// </summary>
/// <remarks>Ported from the BOQ block of FramewinToBIM's script. The rates are the ones it shipped with.</remarks>
public static class InpQuantities
{
    /// <summary>Rs per cubic metre of concrete.</summary>
    public const double RateConcrete = 4000.0;

    /// <summary>Rs per square metre of formwork.</summary>
    public const double RateFormwork = 300.0;

    /// <summary>Rs per kilogram of steel.</summary>
    public const double RateSteel = 70.0;

    /// <summary>kg of reinforcement per m³ of column concrete.</summary>
    public const double SteelColumn = 120.0;

    /// <summary>kg per m³ of beam concrete.</summary>
    public const double SteelBeam = 110.0;

    /// <summary>kg per m³ of slab concrete.</summary>
    public const double SteelSlab = 80.0;

    /// <summary>Steel per m³ for a kind.</summary>
    public static double SteelPerCubicMetre(TakeOffKind kind) => kind switch
    {
        TakeOffKind.Column => SteelColumn,
        TakeOffKind.Beam => SteelBeam,
        _ => SteelSlab,
    };

    /// <summary>Totals of the items of one kind.</summary>
    public static TakeOffTotals Totals(IEnumerable<TakeOffItem> items, TakeOffKind kind)
    {
        ArgumentNullException.ThrowIfNull(items);
        var mine = items.Where(i => i.Kind == kind).ToList();
        var volume = mine.Sum(i => i.VolumeM3);
        return new TakeOffTotals(mine.Count, volume, mine.Sum(i => i.FormworkM2), mine.Sum(i => i.LengthM), mine.Sum(i => i.AreaM2), volume * SteelPerCubicMetre(kind));
    }

    /// <summary>The seven BOQ lines.</summary>
    public static IReadOnlyList<BoqLine> Bill(IReadOnlyList<TakeOffItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var columns = Totals(items, TakeOffKind.Column);
        var beams = Totals(items, TakeOffKind.Beam);
        var slabs = Totals(items, TakeOffKind.Slab);
        return
        [
            new(1, "Concrete in columns", "Cu.m", Math.Round(columns.VolumeM3, 3), RateConcrete),
            new(2, "Concrete in beams", "Cu.m", Math.Round(beams.VolumeM3, 3), RateConcrete),
            new(3, "Concrete in slabs", "Cu.m", Math.Round(slabs.VolumeM3, 3), RateConcrete),
            new(4, "Formwork to columns", "Sq.m", Math.Round(columns.FormworkM2, 3), RateFormwork),
            new(5, "Formwork to beams", "Sq.m", Math.Round(beams.FormworkM2, 3), RateFormwork),
            new(6, "Formwork to slabs (soffit)", "Sq.m", Math.Round(slabs.FormworkM2, 3), RateFormwork),
            new(7, "Reinforcement steel (estimated)", "kg", Math.Round(columns.SteelKg + beams.SteelKg + slabs.SteelKg, 1), RateSteel),
        ];
    }

    /// <summary>"300 x 600" in a type name as (300, 600), when the type has no b and h to read.</summary>
    public static (double? B, double? H) SizeFromName(string? name)
    {
        var match = Regex.Match(name ?? string.Empty, @"(\d+(?:\.\d+)?)\s*[xX]\s*(\d+(?:\.\d+)?)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        if (!match.Success)
        {
            return (null, null);
        }

        return (double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture));
    }

    /// <summary>Items sorted the way the sheets list them: by level elevation, then mark.</summary>
    public static IReadOnlyList<TakeOffItem> Sorted(IEnumerable<TakeOffItem> items) =>
        (items ?? throw new ArgumentNullException(nameof(items))).OrderBy(i => i.LevelElevation).ThenBy(i => i.Mark, StringComparer.Ordinal).ToList();

    /// <summary>The workbook's file name: "&lt;inp name&gt;_BOQ_&lt;stamp&gt;.xlsx".</summary>
    public static string FileName(string inpPath, DateTime when)
    {
        var root = System.IO.Path.GetFileNameWithoutExtension(inpPath);
        return $"{(string.IsNullOrEmpty(root) ? "INP" : root)}_BOQ_{when.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)}.xlsx";
    }
}
