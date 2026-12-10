using System.Globalization;

namespace AnonGee.Core.Units;

/// <summary>
/// Length conversions between the units people type and Revit's internal unit (decimal feet).
/// </summary>
/// <remarks>
/// Kept in Core (no Revit reference) so geometry and parsing code that works in millimetres
/// can be unit-tested anywhere. The factors are exact by definition (1 ft = 304.8 mm).
/// </remarks>
public static class Length
{
    /// <summary>Millimetres in one foot, exactly.</summary>
    public const double MillimetresPerFoot = 304.8;

    /// <summary>Revit's short-curve tolerance is about 1/256 ft (~1.19 mm); half a millimetre is a safe "same point".</summary>
    public const double DefaultToleranceMm = 0.5;

    /// <summary>Millimetres to feet.</summary>
    public static double MmToFeet(double millimetres) => millimetres / MillimetresPerFoot;

    /// <summary>Feet to millimetres.</summary>
    public static double FeetToMm(double feet) => feet * MillimetresPerFoot;

    /// <summary>Metres to feet.</summary>
    public static double MetresToFeet(double metres) => metres * 1000.0 / MillimetresPerFoot;

    /// <summary>Feet to metres.</summary>
    public static double FeetToMetres(double feet) => feet * MillimetresPerFoot / 1000.0;

    /// <summary>
    /// Rounds <paramref name="value"/> to the nearest multiple of <paramref name="step"/>
    /// (for example 1234.4 mm to the nearest 5 mm gives 1235). A step of 0 or less returns the value.
    /// </summary>
    public static double RoundTo(double value, double step) =>
        step <= 0 ? value : Math.Round(value / step, MidpointRounding.AwayFromZero) * step;

    /// <summary>
    /// Parses a length typed by the user in invariant or current culture ("1200", "1,200.5", "1200 mm").
    /// A trailing unit of mm, cm, m or ft is honoured; no unit means millimetres.
    /// </summary>
    /// <returns>The value in millimetres, or null when the text is not a length.</returns>
    public static double? ParseMillimetres(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var trimmed = text.Trim().ToLowerInvariant();
        var factor = 1.0;
        foreach (var (suffix, toMm) in Suffixes)
        {
            if (trimmed.EndsWith(suffix, StringComparison.Ordinal))
            {
                trimmed = trimmed[..^suffix.Length].TrimEnd();
                factor = toMm;
                break;
            }
        }

        if (double.TryParse(trimmed, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var value)
            || double.TryParse(trimmed, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out value))
        {
            return double.IsFinite(value) ? value * factor : null;
        }

        return null;
    }

    // Longest suffix first so "mm" is not read as "m".
    private static readonly (string Suffix, double ToMm)[] Suffixes =
    [
        ("mm", 1.0),
        ("cm", 10.0),
        ("ft", MillimetresPerFoot),
        ("m", 1000.0),
    ];
}
