using System.Text.Json.Serialization;

namespace AnonGee.Core.DistanceRounding;

/// <summary>What each direction group is measured from.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DatumKind>))]
public enum DatumKind
{
    /// <summary>The user picks a correct element per group.</summary>
    Element,

    /// <summary>The user picks a correct point per group.</summary>
    Point,
}

/// <summary>Which distance is rounded.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DistanceReference>))]
public enum DistanceReference
{
    /// <summary>Centre to centre (walls: core centreline).</summary>
    CentreToCentre,

    /// <summary>Face to face (walls: core faces).</summary>
    FaceToFace,
}

/// <summary>How the target distance is rounded.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<RoundingMode>))]
public enum RoundingMode
{
    /// <summary>Nearest multiple of an increment (1, 2, 5 or 10 mm).</summary>
    NearestMultiple,

    /// <summary>A number of decimal places of a millimetre.</summary>
    DecimalPlaces,
}

/// <summary>
/// Round Element Distance inputs, remembered between sessions. Defaults are those of the
/// pyRevit tool (RoundElementDist 1.1.0).
/// </summary>
public sealed class DistanceRoundingSettings
{
    /// <summary>Shifts at or under this (mm) count as already correct.</summary>
    public const double IgnoreBelowMm = 0.05;

    /// <summary>A face gap under this (mm) means the two elements touch; touching pairs are never "corrected".</summary>
    public const double TouchingBelowMm = 1.0;

    /// <summary>Offset of a placed dimension line from the datum, mm.</summary>
    public const double DimensionOffsetMm = 1500.0;

    /// <summary>Increments offered for <see cref="RoundingMode.NearestMultiple"/>, mm.</summary>
    public static IReadOnlyList<double> Increments { get; } = [1, 2, 5, 10];

    /// <summary>Decimal places offered for <see cref="RoundingMode.DecimalPlaces"/>.</summary>
    public static IReadOnlyList<int> DecimalChoices { get; } = [0, 1, 2, 3];

    /// <summary>Datum per group.</summary>
    public DatumKind Datum { get; set; } = DatumKind.Element;

    /// <summary>Distance measured.</summary>
    public DistanceReference Reference { get; set; } = DistanceReference.CentreToCentre;

    /// <summary>Rounding mode.</summary>
    public RoundingMode Mode { get; set; } = RoundingMode.NearestMultiple;

    /// <summary>Increment for <see cref="RoundingMode.NearestMultiple"/>, mm.</summary>
    public double Increment { get; set; } = 5.0;

    /// <summary>Decimal places for <see cref="RoundingMode.DecimalPlaces"/>.</summary>
    public int Decimals { get; set; } = 3;

    /// <summary>Never move an element further than this automatically, mm.</summary>
    public double MaxShiftMm { get; set; } = 25.0;

    /// <summary>Direction grouping tolerance, degrees.</summary>
    public double AngleToleranceDegrees { get; set; } = 0.5;

    /// <summary>Place a dimension from the datum to each corrected element (plan views only).</summary>
    public bool PlaceDimensions { get; set; }

    /// <summary>The distance <paramref name="valueMm"/> should be, under the current rounding rule.</summary>
    public double RoundTarget(double valueMm)
    {
        if (Mode == RoundingMode.NearestMultiple)
        {
            return Increment <= 0 ? valueMm : HalfUp(valueMm / Increment) * Increment;
        }

        var factor = Math.Pow(10, Decimals);
        return HalfUp(valueMm * factor) / factor;
    }

    /// <summary>"multiple of 5 mm" or "3 decimals", for reports.</summary>
    public string DescribeRounding() =>
        Mode == RoundingMode.NearestMultiple
            ? FormattableString.Invariant($"multiple of {Increment:0.###} mm")
            : FormattableString.Invariant($"{Decimals} decimals");

    /// <summary>Half away from zero; Python's round() is banker's rounding, which the tool deliberately avoided.</summary>
    internal static double HalfUp(double value) => value >= 0 ? Math.Floor(value + 0.5) : Math.Ceiling(value - 0.5);
}
