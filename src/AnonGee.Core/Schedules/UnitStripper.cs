using System.Globalization;

namespace AnonGee.Core.Schedules;

/// <summary>
/// Turns "1,250 mm" or "3.5 m³" into the number 1250 or 3.5 so Excel can sum it; leaves codes,
/// ranges and other text alone.
/// </summary>
/// <remarks>
/// Ported from the pyRevit Export Schedule tool. Only a leading number followed by a known
/// unit (or nothing) is converted. "12B" and "10-20" stay text. Superscripts and the "Â"
/// left behind by UTF-8 read as Latin-1 are normalised before the unit is looked up.
/// </remarks>
public static class UnitStripper
{
    private static readonly HashSet<string> KnownUnits = new(new[]
    {
        // length
        "mm", "cm", "m", "km",
        // area
        "mm2", "cm2", "m2", "km2", "sq m", "sqm", "mm²", "cm²", "m²",
        // volume
        "mm3", "cm3", "m3", "cu m", "cum", "mm³", "cm³", "m³",
        // mass
        "g", "kg", "t", "ton", "tonne",
        // mass per length / area / volume
        "kg/m", "kg/m2", "kg/m3", "kg/cm2", "kg/m²", "kg/m³",
        // force / pressure
        "n", "kn", "kn/m", "kn/m2", "n/mm2", "n/mm²", "pa", "kpa", "mpa",
        // misc
        "l", "ml", "deg", "°", "%",
    }.Select(Normalize), StringComparer.Ordinal);

    /// <summary>
    /// The number in <paramref name="value"/> when it is "number [unit]": a <see cref="long"/> when
    /// whole, else a <see cref="double"/>. Anything else is returned unchanged.
    /// </summary>
    public static object Strip(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var s = value.Trim();
        if (s.Length == 0)
        {
            return value;
        }

        var i = 0;
        var sign = string.Empty;
        if (s[0] is '+' or '-')
        {
            sign = s[0].ToString();
            i = 1;
        }

        var digits = new System.Text.StringBuilder();
        var seenDot = false;
        for (; i < s.Length; i++)
        {
            var ch = s[i];
            if (char.IsAsciiDigit(ch))
            {
                digits.Append(ch);
            }
            else if (ch == '.' && !seenDot)
            {
                digits.Append(ch);
                seenDot = true;
            }
            else if (ch != ',')
            {
                break; // ',' is a thousands separator and is skipped.
            }
        }

        if (digits.Length == 0)
        {
            return value; // No leading number: text.
        }

        var rest = s[i..];
        if (rest.Length > 0 && !KnownUnits.Contains(Normalize(rest)))
        {
            return value; // Trailing text is not a unit ("12B", "10-20").
        }

        if (!double.TryParse(sign + digits, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            return value; // "." alone.
        }

        return number == Math.Floor(number) && Math.Abs(number) < 9.0e15 ? (object)(long)number : number;
    }

    /// <summary>Lower case, superscripts to digits, encoding artefacts and spaces removed.</summary>
    internal static string Normalize(string unit) =>
        unit.Trim().ToLowerInvariant()
            .Replace('²', '2')
            .Replace('³', '3')
            .Replace("â", string.Empty, StringComparison.Ordinal)
            .Replace("Â", string.Empty, StringComparison.Ordinal)
            .Replace(" ", string.Empty, StringComparison.Ordinal);
}
