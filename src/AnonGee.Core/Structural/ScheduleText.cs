using System.Globalization;
using System.Text;

namespace AnonGee.Core.Structural;

/// <summary>
/// Small text rules every schedule reader shares: folding names for comparison, and
/// printing numbers the way the schedule (and the pyRevit tools before) printed them.
/// </summary>
public static class ScheduleText
{
    /// <summary>
    /// Lowercase, letters and digits only: the key sheet names, headings and level names
    /// are compared on. "Cover Top", "cover_top" and "CoverTop" all fold to "covertop".
    /// </summary>
    public static string Fold(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            if (char.IsLetterOrDigit(ch))
            {
                builder.Append(char.ToLowerInvariant(ch));
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// A number in Python's <c>{:g}</c> form: six significant digits, no trailing zeros,
    /// exponent only for very large or very small values. 2400.0 prints "2400", 12.5 "12.5".
    /// </summary>
    public static string G(double value)
    {
        if (double.IsNaN(value))
        {
            return "nan";
        }

        if (double.IsInfinity(value))
        {
            return value > 0 ? "inf" : "-inf";
        }

        if (value == 0)
        {
            return "0";
        }

        var scientific = value.ToString("E5", CultureInfo.InvariantCulture);
        var exponent = int.Parse(scientific[(scientific.IndexOf('E', StringComparison.Ordinal) + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        if (exponent is < -4 or >= 6)
        {
            var mantissa = scientific[..scientific.IndexOf('E', StringComparison.Ordinal)];
            mantissa = TrimZeros(mantissa);
            var sign = exponent < 0 ? "-" : "+";
            return $"{mantissa}e{sign}{Math.Abs(exponent).ToString("00", CultureInfo.InvariantCulture)}";
        }

        var decimals = Math.Max(0, 5 - exponent);
        return TrimZeros(value.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));
    }

    /// <summary>A nullable number as <see cref="G(double)"/>, or "0" when there is none.</summary>
    public static string G(double? value) => G(value ?? 0.0);

    /// <summary>A number rounded to whole units, as Python's <c>{:.0f}</c>.</summary>
    public static string F0(double value) => Fixed(value, 0);

    /// <summary>A number with <paramref name="decimals"/> places, invariant culture.</summary>
    public static string Fixed(double value, int decimals) =>
        value.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    /// <summary>A whole number, invariant culture.</summary>
    public static string N(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>A signed whole number with its sign, as Python's <c>{:+.0f}</c>.</summary>
    public static string WithSign(double value, int decimals) =>
        (value >= 0 ? "+" : string.Empty) + Fixed(value, decimals);

    /// <summary>
    /// A value as a type name shows it: 600.0 reads "600", 0.45 reads "0.45"
    /// (Python's <c>str</c> of an int or float).
    /// </summary>
    public static string Plain(double value)
    {
        if (Math.Abs(value - Math.Round(value)) < 1e-6)
        {
            return Math.Round(value).ToString("0", CultureInfo.InvariantCulture);
        }

        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    private static string TrimZeros(string text)
    {
        if (!text.Contains('.', StringComparison.Ordinal))
        {
            return text;
        }

        text = text.TrimEnd('0');
        return text.EndsWith('.') ? text[..^1] : text;
    }
}
